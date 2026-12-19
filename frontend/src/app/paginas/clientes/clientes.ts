import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { debounceTime, distinctUntilChanged, firstValueFrom, map, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Cliente, ClienteResumen, Pagina } from '../../core/modelos';
import { DatosCliente, DialogoCliente } from './dialogo-cliente';

/** Clientes de la empresa: buscar por nombre o documento y crear. */
@Component({
  selector: 'app-clientes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatPaginatorModule,
    MatProgressBarModule, MatTableModule,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Clientes</h1>
      <button mat-flat-button (click)="nuevo()"><mat-icon>person_add</mat-icon> Cliente nuevo</button>
    </div>
    <div class="fila-filtros">
      <mat-form-field class="buscar">
        <mat-label>Buscar por nombre o documento</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput [formControl]="buscar" />
      </mat-form-field>
    </div>
    @if (clientes.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (clientes.error()) { <p class="negativo">{{ error(clientes.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="clientes.value()?.items ?? []">
        <ng-container matColumnDef="nombre">
          <th mat-header-cell *matHeaderCellDef>Nombre</th>
          <td mat-cell *matCellDef="let c">{{ c.nombre }}</td>
        </ng-container>
        <ng-container matColumnDef="documento">
          <th mat-header-cell *matHeaderCellDef>Documento</th>
          <td mat-cell *matCellDef="let c">{{ c.tipoDocumento.toUpperCase() }} {{ c.numeroDocumento }}</td>
        </ng-container>
        <ng-container matColumnDef="telefono">
          <th mat-header-cell *matHeaderCellDef>Teléfono</th>
          <td mat-cell *matCellDef="let c">{{ c.telefono }}</td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila.id)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay clientes con esa búsqueda.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="clientes.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="tamano()" [pageSizeOptions]="[20, 50, 100]" (page)="paginar($event)" />
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .buscar { flex: 1 1 320px; max-width: 480px; }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Clientes {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  protected readonly error = mensajeError;
  protected readonly columnas = ['nombre', 'documento', 'telefono'];
  protected readonly pagina = signal(0);
  protected readonly tamano = signal(20);
  protected readonly buscar = new FormControl('', { nonNullable: true });
  private readonly texto = toSignal(
    this.buscar.valueChanges.pipe(startWith(''), debounceTime(300), map(t => t.trim()), distinctUntilChanged()),
    { initialValue: '' },
  );

  constructor() {
    this.buscar.valueChanges.subscribe(() => this.pagina.set(0));
  }

  protected readonly clientes = rxResource({
    params: () => ({ q: this.texto(), pagina: this.pagina(), tamano: this.tamano() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', params.tamano);
      if (params.q) p = p.set('q', params.q);
      return this.http.get<Pagina<ClienteResumen>>(api('/api/v1/clientes'), { params: p });
    },
  });

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
    this.tamano.set(e.pageSize);
  }

  protected abrir(id: string): void {
    void this.router.navigate(['/clientes', id]);
  }

  protected async nuevo(): Promise<void> {
    const c = await firstValueFrom(
      this.dialogo.open<DialogoCliente, DatosCliente, Cliente>(DialogoCliente, { data: { completo: true } }).afterClosed(),
    );
    if (c) this.abrir(c.id);
  }
}
