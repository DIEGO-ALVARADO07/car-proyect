import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { api, mensajeError } from '../../core/api';
import { OrdenResumen, Pagina } from '../../core/modelos';
import { ESTADOS_ORDEN } from '../../core/textos';
import { PestanasCompras } from './pestanas';

/** Órdenes de compra, la más reciente primero. */
@Component({
  selector: 'app-ordenes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatFormFieldModule, MatIconModule, MatPaginatorModule, MatProgressBarModule,
    MatSelectModule, MatTableModule, PestanasCompras,
  ],
  template: `
    <h1 class="titulo-pagina">Compras</h1>
    <app-pestanas-compras />
    <div class="fila-filtros">
      <mat-form-field>
        <mat-label>Estado</mat-label>
        <mat-select [value]="estado()" (selectionChange)="estado.set($event.value); pagina.set(0)">
          <mat-option value="">Todas</mat-option>
          @for (e of estados; track e[0]) { <mat-option [value]="e[0]">{{ e[1] }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <span class="crece"></span>
      <a mat-flat-button routerLink="/compras/ordenes/nueva"><mat-icon>add</mat-icon> Orden nueva</a>
    </div>
    @if (ordenes.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (ordenes.error()) { <p class="negativo">{{ error(ordenes.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="ordenes.value()?.items ?? []">
        <ng-container matColumnDef="numero">
          <th mat-header-cell *matHeaderCellDef>Número</th>
          <td mat-cell *matCellDef="let o">{{ o.numero }}</td>
        </ng-container>
        <ng-container matColumnDef="fecha">
          <th mat-header-cell *matHeaderCellDef>Fecha</th>
          <td mat-cell *matCellDef="let o">{{ o.fecha | date: 'mediumDate' }}</td>
        </ng-container>
        <ng-container matColumnDef="proveedor">
          <th mat-header-cell *matHeaderCellDef>Proveedor</th>
          <td mat-cell *matCellDef="let o">{{ o.proveedorNombre }}</td>
        </ng-container>
        <ng-container matColumnDef="productos">
          <th mat-header-cell *matHeaderCellDef class="numero">Productos</th>
          <td mat-cell *matCellDef="let o" class="numero">{{ o.productos }}</td>
        </ng-container>
        <ng-container matColumnDef="total">
          <th mat-header-cell *matHeaderCellDef class="numero">Estimado</th>
          <td mat-cell *matCellDef="let o" class="numero">{{ o.totalEstimado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
        </ng-container>
        <ng-container matColumnDef="estado">
          <th mat-header-cell *matHeaderCellDef>Estado</th>
          <td mat-cell *matCellDef="let o">{{ textos[o.estado] }}</td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay órdenes.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="ordenes.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .crece { flex: 1; }
    .mat-column-numero, .mat-column-fecha, .mat-column-total { white-space: nowrap; }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Ordenes {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  protected readonly error = mensajeError;
  protected readonly textos = ESTADOS_ORDEN;
  protected readonly estados = Object.entries(ESTADOS_ORDEN);
  protected readonly columnas = ['numero', 'fecha', 'proveedor', 'productos', 'total', 'estado'];
  protected readonly estado = signal('');
  protected readonly pagina = signal(0);

  protected readonly ordenes = rxResource({
    params: () => ({ estado: this.estado(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 20);
      if (params.estado) p = p.set('estado', params.estado);
      return this.http.get<Pagina<OrdenResumen>>(api('/api/v1/compras/ordenes'), { params: p });
    },
  });

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected abrir(o: OrdenResumen): void {
    void this.router.navigate(['/compras/ordenes', o.id]);
  }
}
