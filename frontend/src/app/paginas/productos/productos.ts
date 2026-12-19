import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { Pagina, Producto } from '../../core/modelos';
import { Sesion } from '../../core/sesion';

/** RF-CAT-04: productos con búsqueda, estado y paginación. Costo y margen solo con permiso (RF-CAT-09). */
@Component({
  selector: 'app-productos',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, CurrencyPipe, DecimalPipe, MatTableModule, MatPaginatorModule, MatFormFieldModule, MatInputModule,
    MatSelectModule, MatIconModule, MatChipsModule, MatProgressBarModule, MatButtonModule, RouterLink,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Productos</h1>
      <div class="botones">
        <button mat-stroked-button (click)="excel()"><mat-icon>download</mat-icon> Excel</button>
        @if (verCostos) {
          <button mat-stroked-button (click)="valorizado()"><mat-icon>request_quote</mat-icon> Inventario valorizado</button>
        }
        @if (sesion.tiene('productos.gestionar')) {
          <a mat-stroked-button routerLink="/productos/catalogo"><mat-icon>category</mat-icon> Categorías y marcas</a>
          <a mat-stroked-button routerLink="/productos/pendientes"><mat-icon>checklist</mat-icon> Pendientes</a>
          <a mat-flat-button routerLink="/productos/nuevo"><mat-icon>add</mat-icon> Producto nuevo</a>
        }
      </div>
    </div>
    <div class="fila-filtros">
      <mat-form-field class="buscar">
        <mat-label>Buscar por referencia o nombre</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput [formControl]="buscar" />
      </mat-form-field>
      <mat-form-field>
        <mat-label>Estado</mat-label>
        <mat-select [value]="estado()" (selectionChange)="estado.set($event.value); pagina.set(0)">
          <mat-option value="">Todos</mat-option>
          <mat-option value="activo">Activos</mat-option>
          <mat-option value="pendiente">Pendientes por completar</mat-option>
          <mat-option value="inactivo">Inactivos</mat-option>
        </mat-select>
      </mat-form-field>
    </div>

    @if (productos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (productos.error(); as e) { <p class="error">{{ mensaje(e) }}</p> }

    <div class="tabla">
      <table mat-table [dataSource]="productos.value()?.items ?? []">
        <ng-container matColumnDef="referencia">
          <th mat-header-cell *matHeaderCellDef>Referencia</th>
          <td mat-cell *matCellDef="let p">{{ p.referencia }}</td>
        </ng-container>
        <ng-container matColumnDef="nombre">
          <th mat-header-cell *matHeaderCellDef>Nombre</th>
          <td mat-cell *matCellDef="let p">
            {{ p.nombre ?? '—' }}
            @if (p.estado !== 'activo') {
              <mat-chip-set><mat-chip [class]="p.estado">{{ p.estado === 'pendiente' ? 'Pendiente' : 'Inactivo' }}</mat-chip></mat-chip-set>
            }
          </td>
        </ng-container>
        <ng-container matColumnDef="categoria">
          <th mat-header-cell *matHeaderCellDef>Categoría</th>
          <td mat-cell *matCellDef="let p">{{ p.categoriaNombre ?? '—' }}</td>
        </ng-container>
        <ng-container matColumnDef="marca">
          <th mat-header-cell *matHeaderCellDef>Marca</th>
          <td mat-cell *matCellDef="let p">{{ p.marcaNombre ?? '—' }}</td>
        </ng-container>
        <ng-container matColumnDef="precio">
          <th mat-header-cell *matHeaderCellDef class="numero">Precio</th>
          <td mat-cell *matCellDef="let p" class="numero">{{ p.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
        </ng-container>
        <ng-container matColumnDef="costo">
          <th mat-header-cell *matHeaderCellDef class="numero">Costo</th>
          <td mat-cell *matCellDef="let p" class="numero">{{ p.costo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
        </ng-container>
        <ng-container matColumnDef="margen">
          <th mat-header-cell *matHeaderCellDef class="numero">Margen</th>
          <td mat-cell *matCellDef="let p" class="numero">{{ p.margenPct === null ? '—' : (p.margenPct | number: '1.0-1') + ' %' }}</td>
        </ng-container>
        <ng-container matColumnDef="stock">
          <th mat-header-cell *matHeaderCellDef class="numero">Stock</th>
          <td mat-cell *matCellDef="let p" class="numero" [class.bajo]="p.stock <= p.stockMinimo && p.stockMinimo > 0">
            {{ p.stock | number: '1.0-3' }}
          </td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas; sticky: true"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila)"></tr>
        <tr class="mat-row" *matNoDataRow>
          <td class="vacio" [attr.colspan]="columnas.length">{{ productos.isLoading() ? 'Cargando…' : 'No hay productos con ese filtro.' }}</td>
        </tr>
      </table>
    </div>
    <mat-paginator
      [length]="productos.value()?.total ?? 0"
      [pageIndex]="pagina()"
      [pageSize]="tamano()"
      [pageSizeOptions]="[20, 50, 100]"
      (page)="cambiarPagina($event)"
      aria-label="Páginas de productos"
    />
  `,
  styles: `
    .buscar { flex: 1 1 320px; }
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .botones { display: flex; gap: 8px; flex-wrap: wrap; }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
    .tabla { overflow: auto; }
    table { width: 100%; }
    .bajo { color: var(--mat-sys-error); font-weight: 600; }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
    mat-chip-set { display: inline-block; margin-left: 8px; vertical-align: middle; }
    .error { color: var(--mat-sys-error); }
  `,
})
export class Productos {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly verCostos = this.sesion.tiene('productos.ver_costos');
  protected readonly mensaje = mensajeError;

  protected readonly buscar = new FormControl('', { nonNullable: true });
  private readonly texto = toSignal(this.buscar.valueChanges.pipe(startWith(''), debounceTime(300), distinctUntilChanged()), {
    initialValue: '',
  });
  protected readonly estado = signal('');
  protected readonly pagina = signal(0);
  protected readonly tamano = signal(20);
  protected readonly columnas = this.verCostos
    ? ['referencia', 'nombre', 'categoria', 'marca', 'precio', 'costo', 'margen', 'stock']
    : ['referencia', 'nombre', 'categoria', 'marca', 'precio', 'stock'];

  protected readonly productos = rxResource({
    params: () => ({ buscar: this.texto(), estado: this.estado(), pagina: this.pagina(), tamano: this.tamano() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', params.tamano);
      if (params.buscar.trim()) p = p.set('buscar', params.buscar.trim());
      if (params.estado) p = p.set('estado', params.estado);
      return this.http.get<Pagina<Producto>>(api('/api/v1/productos'), { params: p });
    },
  });

  constructor() {
    // Una búsqueda nueva vuelve a la primera página.
    this.buscar.valueChanges.subscribe(() => this.pagina.set(0));
  }

  protected abrir(p: Producto): void {
    void this.router.navigate(['/productos', p.id]);
  }

  protected async excel(): Promise<void> {
    let p = new HttpParams();
    if (this.buscar.value.trim()) p = p.set('buscar', this.buscar.value.trim());
    if (this.estado()) p = p.set('estado', this.estado());
    try {
      await descargar(this.http, '/api/v1/productos/excel', p, 'productos.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async valorizado(): Promise<void> {
    try {
      await descargar(this.http, '/api/v1/inventario/valorizado/excel', undefined, 'inventario-valorizado.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected cambiarPagina(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
    this.tamano.set(e.pageSize);
  }
}
