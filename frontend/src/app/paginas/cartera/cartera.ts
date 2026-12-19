import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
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
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { CreditoResumen, Pagina } from '../../core/modelos';
import { ESTADOS_CREDITO } from '../../core/textos';

/** RF-CAR-05: cartera con saldo, próxima cuota, días de mora y estado. */
@Component({
  selector: 'app-cartera',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTableModule,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Cartera</h1>
      <div class="botones">
        <a mat-stroked-button routerLink="/cartera/agenda"><mat-icon>event_note</mat-icon> Agenda de cobro</a>
        <button mat-stroked-button (click)="excel()" [disabled]="descargando()"><mat-icon>download</mat-icon> Excel</button>
      </div>
    </div>
    <form class="fila-filtros" [formGroup]="filtros">
      <mat-form-field>
        <mat-label>Estado</mat-label>
        <mat-select formControlName="estado">
          <mat-option value="">Todos</mat-option>
          <mat-option value="vencido">En mora</mat-option>
          <mat-option value="al_dia">Al día</mat-option>
          <mat-option value="pagado">Pagados</mat-option>
          <mat-option value="anulado">Anulados</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Mora mínima (días)</mat-label>
        <input matInput type="number" min="0" formControlName="moraMinima" />
      </mat-form-field>
    </form>
    @if (creditos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (creditos.error()) { <p class="negativo">{{ error(creditos.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="creditos.value()?.items ?? []">
        <ng-container matColumnDef="cliente">
          <th mat-header-cell *matHeaderCellDef>Cliente</th>
          <td mat-cell *matCellDef="let c">{{ c.clienteNombre }}<br /><small>{{ c.clienteDocumento }}</small></td>
        </ng-container>
        <ng-container matColumnDef="venta">
          <th mat-header-cell *matHeaderCellDef>Venta</th>
          <td mat-cell *matCellDef="let c">{{ c.ventaNumero }}</td>
        </ng-container>
        <ng-container matColumnDef="saldo">
          <th mat-header-cell *matHeaderCellDef class="numero">Saldo</th>
          <td mat-cell *matCellDef="let c" class="numero">{{ c.estado === 'al_dia' || c.estado === 'vencido' ? (c.saldo | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '—' }}</td>
        </ng-container>
        <ng-container matColumnDef="proxima">
          <th mat-header-cell *matHeaderCellDef>Próxima cuota</th>
          <td mat-cell *matCellDef="let c">
            @if (c.proximaCuotaFecha) { {{ c.proximaCuotaFecha | date: 'mediumDate' }} · {{ c.proximaCuotaValor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} } @else { — }
          </td>
        </ng-container>
        <ng-container matColumnDef="mora">
          <th mat-header-cell *matHeaderCellDef class="numero">Mora</th>
          <td mat-cell *matCellDef="let c" class="numero" [class.negativo]="c.diasMora > 0">{{ c.diasMora > 0 ? c.diasMora + ' días' : '—' }}</td>
        </ng-container>
        <ng-container matColumnDef="estado">
          <th mat-header-cell *matHeaderCellDef>Estado</th>
          <td mat-cell *matCellDef="let c">{{ estados[c.estado] }}</td>
        </ng-container>
        <ng-container matColumnDef="responsable">
          <th mat-header-cell *matHeaderCellDef>Responsable</th>
          <td mat-cell *matCellDef="let c">{{ c.responsableNombre }}</td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay créditos con estos filtros.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="creditos.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="tamano()" [pageSizeOptions]="[20, 50, 100]" (page)="paginar($event)" />
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .botones { display: flex; gap: 8px; flex-wrap: wrap; }
    .mat-column-saldo, .mat-column-mora, .mat-column-venta { white-space: nowrap; }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Cartera {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_CREDITO;
  protected readonly columnas = ['cliente', 'venta', 'saldo', 'proxima', 'mora', 'estado', 'responsable'];
  protected readonly pagina = signal(0);
  protected readonly tamano = signal(20);
  protected readonly descargando = signal(false);
  protected readonly filtros = new FormGroup({
    estado: new FormControl('', { nonNullable: true }),
    moraMinima: new FormControl<number | null>(null),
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

  protected readonly creditos = rxResource({
    params: () => ({ ...this.valores(), pagina: this.pagina(), tamano: this.tamano() }),
    stream: ({ params }) =>
      this.http.get<Pagina<CreditoResumen>>(api('/api/v1/cartera/creditos'), {
        params: this.parametros(params.estado, params.moraMinima).set('pagina', params.pagina + 1).set('tamano', params.tamano),
      }),
  });

  private parametros(estado: string, moraMinima: number | null): HttpParams {
    let p = new HttpParams();
    if (estado) p = p.set('estado', estado);
    if (moraMinima) p = p.set('moraMinima', moraMinima);
    return p;
  }

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
    this.tamano.set(e.pageSize);
  }

  protected abrir(c: CreditoResumen): void {
    void this.router.navigate(['/cartera', c.id]);
  }

  protected async excel(): Promise<void> {
    this.descargando.set(true);
    try {
      const f = this.filtros.getRawValue();
      await descargar(this.http, '/api/v1/cartera/creditos/excel', this.parametros(f.estado, f.moraMinima), 'cartera.xlsx');
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.descargando.set(false);
    }
  }
}
