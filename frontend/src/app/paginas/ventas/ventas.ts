import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, map, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Pagina, VentaResumen } from '../../core/modelos';
import { FACTURACION } from '../../core/textos';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';

/** RF-VEN-14: historial de ventas con filtros. El vendedor ve las suyas; el Dueño, todas. */
@Component({
  selector: 'app-ventas',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule,
    RouterLink,
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTableModule,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Ventas</h1>
      <div class="botones">
        <button mat-stroked-button (click)="excel()" [disabled]="descargando()">
          <mat-icon>download</mat-icon> Excel
        </button>
        <a mat-flat-button routerLink="/ventas/nueva"
          ><mat-icon>point_of_sale</mat-icon> Nueva venta</a
        >
      </div>
    </div>

    <form class="fila-filtros" [formGroup]="filtros">
      <mat-form-field>
        <mat-label>Número</mat-label>
        <input matInput formControlName="numero" placeholder="V-0001" />
      </mat-form-field>
      <mat-form-field>
        <mat-label>Fechas</mat-label>
        <mat-date-range-input [rangePicker]="rango">
          <input matStartDate formControlName="desde" placeholder="Desde" />
          <input matEndDate formControlName="hasta" placeholder="Hasta" />
        </mat-date-range-input>
        <mat-datepicker-toggle matIconSuffix [for]="rango" />
        <mat-date-range-picker #rango />
      </mat-form-field>
      <mat-form-field>
        <mat-label>Tipo</mat-label>
        <mat-select formControlName="tipo">
          <mat-option value="">Todas</mat-option>
          <mat-option value="contado">Contado</mat-option>
          <mat-option value="credito">Crédito</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Estado</mat-label>
        <mat-select formControlName="estado">
          <mat-option value="">Todos</mat-option>
          <mat-option value="registrada">Registradas</mat-option>
          <mat-option value="anulada">Anuladas</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Factura</mat-label>
        <mat-select formControlName="facturacion">
          <mat-option value="">Todas</mat-option>
          <mat-option value="por_facturar">Por facturar</mat-option>
          <mat-option value="facturada">Facturadas</mat-option>
        </mat-select>
      </mat-form-field>
    </form>

    @if (ventas.isLoading()) {
      <mat-progress-bar mode="indeterminate" />
    }
    @if (ventas.error()) {
      <p class="negativo">{{ error(ventas.error()) }}</p>
    }

    <div class="tabla-ancha">
      <table mat-table [dataSource]="ventas.value()?.items ?? []">
        <ng-container matColumnDef="numero">
          <th mat-header-cell *matHeaderCellDef>Número</th>
          <td mat-cell *matCellDef="let v">
            <a [routerLink]="['/ventas', v.id]">{{ v.numero }}</a>
          </td>
        </ng-container>
        <ng-container matColumnDef="fecha">
          <th mat-header-cell *matHeaderCellDef>Fecha</th>
          <td mat-cell *matCellDef="let v">{{ v.fecha | date: 'short' }}</td>
        </ng-container>
        <ng-container matColumnDef="cliente">
          <th mat-header-cell *matHeaderCellDef>Cliente</th>
          <td mat-cell *matCellDef="let v">{{ v.clienteNombre ?? 'Consumidor final' }}</td>
        </ng-container>
        <ng-container matColumnDef="vendedor">
          <th mat-header-cell *matHeaderCellDef>Vendedor</th>
          <td mat-cell *matCellDef="let v">{{ v.vendedorNombre }}</td>
        </ng-container>
        <ng-container matColumnDef="tipo">
          <th mat-header-cell *matHeaderCellDef>Tipo</th>
          <td mat-cell *matCellDef="let v">{{ v.tipo === 'credito' ? 'Crédito' : 'Contado' }}</td>
        </ng-container>
        <ng-container matColumnDef="factura">
          <th mat-header-cell *matHeaderCellDef>Factura</th>
          <td mat-cell *matCellDef="let v">
            {{
              v.numeroFacturaExterna ??
                (v.estado === 'anulada' ? '—' : facturacion[v.estadoFacturacion])
            }}
          </td>
        </ng-container>
        <ng-container matColumnDef="total">
          <th mat-header-cell *matHeaderCellDef class="numero">Total</th>
          <td mat-cell *matCellDef="let v" class="numero">
            @if (v.estado === 'anulada') {
              <span class="tachado">{{
                v.total | currency: 'COP' : 'symbol-narrow' : '1.0-0'
              }}</span>
              Anulada
            } @else {
              {{ v.total | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}
            }
          </td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr
          mat-row
          *matRowDef="let fila; columns: columnas"
          class="fila"
          (click)="abrir(fila)"
        ></tr>
        <tr class="mat-row" *matNoDataRow>
          <td class="vacio" [attr.colspan]="columnas.length">No hay ventas con estos filtros.</td>
        </tr>
      </table>
    </div>
    <mat-paginator
      [length]="ventas.value()?.total ?? 0"
      [pageIndex]="pagina()"
      [pageSize]="tamano()"
      [pageSizeOptions]="[20, 50, 100]"
      (page)="paginar($event)"
    />
  `,
  styles: `
    .encabezado {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 16px;
      flex-wrap: wrap;
    }
    .mat-column-numero,
    .mat-column-fecha,
    .mat-column-total {
      white-space: nowrap;
    }
    .botones {
      display: flex;
      gap: 8px;
      flex-wrap: wrap;
    }
    .fila {
      cursor: pointer;
    }
    .fila:hover {
      background: var(--mat-sys-surface-container-high);
    }
    .tachado {
      text-decoration: line-through;
      color: var(--mat-sys-on-surface-variant);
    }
    .vacio {
      padding: 24px;
      text-align: center;
      color: var(--mat-sys-on-surface-variant);
    }
  `,
})
export class Ventas {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly facturacion = FACTURACION;
  protected readonly error = mensajeError;
  protected readonly columnas = [
    'numero',
    'fecha',
    'cliente',
    'vendedor',
    'tipo',
    'factura',
    'total',
  ];
  protected readonly pagina = signal(0);
  protected readonly tamano = signal(20);

  protected readonly filtros = new FormGroup({
    numero: new FormControl('', { nonNullable: true }),
    desde: new FormControl<Date | null>(null),
    hasta: new FormControl<Date | null>(null),
    tipo: new FormControl('', { nonNullable: true }),
    estado: new FormControl('', { nonNullable: true }),
    facturacion: new FormControl('', { nonNullable: true }),
  });

  private readonly valores = toSignal(
    this.filtros.valueChanges.pipe(
      startWith(this.filtros.value),
      debounceTime(300),
      map(() => this.filtros.getRawValue()),
      distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
    ),
    { initialValue: this.filtros.getRawValue() },
  );

  constructor() {
    this.filtros.valueChanges.subscribe(() => this.pagina.set(0));
  }

  protected readonly descargando = signal(false);

  protected readonly ventas = rxResource({
    params: () => ({ ...this.valores(), pagina: this.pagina(), tamano: this.tamano() }),
    stream: ({ params: f }) =>
      this.http.get<Pagina<VentaResumen>>(api('/api/v1/ventas'), {
        params: this.parametros(f)
          .set('pagina', f.pagina + 1)
          .set('tamano', f.tamano),
      }),
  });

  private parametros(f: ReturnType<typeof this.filtros.getRawValue>): HttpParams {
    let p = new HttpParams();
    if (f.numero.trim()) p = p.set('numero', f.numero.trim());
    if (f.tipo) p = p.set('tipo', f.tipo);
    if (f.estado) p = p.set('estado', f.estado);
    if (f.facturacion) p = p.set('facturacion', f.facturacion);
    // Días completos en la hora local del navegador.
    if (f.desde)
      p = p.set(
        'desde',
        new Date(f.desde.getFullYear(), f.desde.getMonth(), f.desde.getDate()).toISOString(),
      );
    if (f.hasta)
      p = p.set(
        'hasta',
        new Date(f.hasta.getFullYear(), f.hasta.getMonth(), f.hasta.getDate() + 1).toISOString(),
      );
    return p;
  }

  protected async excel(): Promise<void> {
    this.descargando.set(true);
    try {
      await descargar(
        this.http,
        '/api/v1/ventas/excel',
        this.parametros(this.filtros.getRawValue()),
        'ventas.xlsx',
      );
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.descargando.set(false);
    }
  }

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
    this.tamano.set(e.pageSize);
  }

  protected abrir(v: VentaResumen): void {
    void this.router.navigate(['/ventas', v.id]);
  }
}
