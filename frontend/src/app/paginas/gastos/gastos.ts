import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { debounceTime, firstValueFrom, map, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { fechaIso, hoy } from '../../core/fechas';
import { CategoriaGasto, GastosPagina } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { METODOS_PAGO, metodoPago } from '../../core/textos';
import { DatosTexto, DialogoTexto } from '../ventas/dialogos-venta';

interface DatosGasto {
  categorias: CategoriaGasto[];
  puedeCrearCategoria: boolean;
}

/** RF-CAJ-05: registrar un gasto. En efectivo sale por defecto de la caja abierta. */
@Component({
  selector: 'app-dialogo-gasto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatDatepickerModule, MatSlideToggleModule,
    MatButtonModule, MatIconModule, MatTooltipModule,
  ],
  template: `
    <h2 mat-dialog-title>Registrar un gasto</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="gasto" class="formulario" (ngSubmit)="guardar()">
        <div class="con-boton">
          <mat-form-field>
            <mat-label>Categoría</mat-label>
            <mat-select formControlName="categoriaGastoId" required>
              @for (c of categorias(); track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
          @if (datos.puedeCrearCategoria) {
            <button mat-icon-button type="button" (click)="nuevaCategoria()" matTooltip="Categoría nueva" aria-label="Categoría nueva"><mat-icon>add</mat-icon></button>
          }
        </div>
        <mat-form-field>
          <mat-label>Descripción</mat-label>
          <input matInput formControlName="descripcion" maxlength="200" placeholder="Ej.: almuerzo de los empleados" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>Valor</mat-label>
          <input matInput type="number" min="1" formControlName="valor" required />
        </mat-form-field>
        <mat-form-field>
          <mat-label>Método</mat-label>
          <mat-select formControlName="metodoPago">
            @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>Fecha</mat-label>
          <input matInput [matDatepicker]="selector" formControlName="fecha" [max]="hoy" />
          <mat-datepicker-toggle matIconSuffix [for]="selector" />
          <mat-datepicker #selector />
        </mat-form-field>
        @if (valores().metodoPago === 'efectivo') {
          <mat-slide-toggle formControlName="desdeCaja">Sale de mi caja abierta</mat-slide-toggle>
        }
      </form>
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="gasto" type="submit" [disabled]="form.invalid || guardando()">Registrar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: flex; flex-direction: column; gap: 8px; padding-top: 8px; width: min(400px, 76vw); }
    .con-boton { display: flex; align-items: center; gap: 4px; }
    .con-boton mat-form-field { flex: 1; }
  `,
})
export class DialogoGasto {
  protected readonly datos = inject<DatosGasto>(MAT_DIALOG_DATA);
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly ref = inject(MatDialogRef<DialogoGasto, boolean>);
  protected readonly metodos = METODOS_PAGO;
  protected readonly hoy = hoy();
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly categorias = signal(this.datos.categorias.filter(c => c.activa));
  protected readonly form = inject(FormBuilder).group({
    categoriaGastoId: [null as string | null, Validators.required],
    descripcion: [''],
    valor: [null as number | null, [Validators.required, Validators.min(1)]],
    metodoPago: ['efectivo'],
    fecha: [hoy()],
    desdeCaja: [true],
  });
  protected readonly valores = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  protected async nuevaCategoria(): Promise<void> {
    const nombre = await firstValueFrom(
      this.dialogo
        .open<DialogoTexto, DatosTexto, string>(DialogoTexto, { data: { titulo: 'Categoría de gasto nueva', mensaje: '', etiqueta: 'Nombre', boton: 'Crear' } })
        .afterClosed(),
    );
    if (!nombre) return;
    try {
      const c = await firstValueFrom(this.http.post<CategoriaGasto>(api('/api/v1/gastos/categorias'), { nombre }));
      this.categorias.update(cs => [...cs, c]);
      this.form.controls.categoriaGastoId.setValue(c.id);
    } catch (e) {
      this.error.set(mensajeError(e));
    }
  }

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    try {
      await firstValueFrom(
        this.http.post(api('/api/v1/gastos'), {
          categoriaGastoId: v.categoriaGastoId,
          descripcion: v.descripcion?.trim() || null,
          valor: Number(v.valor),
          metodoPago: v.metodoPago,
          fecha: v.fecha ? fechaIso(new Date(v.fecha)) : null,
          desdeCaja: v.metodoPago === 'efectivo' ? v.desdeCaja : false,
        }),
      );
      this.ref.close(true);
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}

/** RF-CAJ-06: categorías de gasto: renombrar y desactivar (las desactivadas ya no se ofrecen). */
@Component({
  selector: 'app-dialogo-categorias-gasto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatIconModule, MatTooltipModule],
  template: `
    <h2 mat-dialog-title>Categorías de gasto</h2>
    <mat-dialog-content>
      <button mat-stroked-button (click)="nueva()"><mat-icon>add</mat-icon> Categoría</button>
      @for (c of categorias.value() ?? []; track c.id) {
        <div class="fila" [class.inactiva]="!c.activa">
          <span class="crece">{{ c.nombre }} @if (!c.activa) { <small>· desactivada</small> }</span>
          <button mat-icon-button (click)="renombrar(c)" aria-label="Renombrar"><mat-icon>edit</mat-icon></button>
          <button mat-icon-button (click)="cambiar(c, c.nombre, !c.activa)" [matTooltip]="c.activa ? 'Desactivar' : 'Activar'" [attr.aria-label]="c.activa ? 'Desactivar' : 'Activar'">
            <mat-icon>{{ c.activa ? 'visibility_off' : 'visibility' }}</mat-icon>
          </button>
        </div>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end"><button mat-flat-button mat-dialog-close>Listo</button></mat-dialog-actions>
  `,
  styles: `
    .fila { display: flex; align-items: center; border-bottom: 1px solid var(--mat-sys-outline-variant); min-height: 44px; width: min(380px, 76vw); }
    .fila.inactiva { opacity: 0.55; }
    .crece { flex: 1; }
    small { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class DialogoCategoriasGasto {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly categorias = rxResource({ stream: () => this.http.get<CategoriaGasto[]>(api('/api/v1/gastos/categorias')) });

  private pedir(titulo: string): Promise<string | undefined> {
    return firstValueFrom(
      this.dialogo.open<DialogoTexto, DatosTexto, string>(DialogoTexto, { data: { titulo, mensaje: '', etiqueta: 'Nombre', boton: 'Guardar' } }).afterClosed(),
    );
  }

  protected async nueva(): Promise<void> {
    const nombre = await this.pedir('Categoría de gasto nueva');
    if (!nombre) return;
    try {
      await firstValueFrom(this.http.post(api('/api/v1/gastos/categorias'), { nombre }));
      this.categorias.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async renombrar(c: CategoriaGasto): Promise<void> {
    const nombre = await this.pedir(`Renombrar «${c.nombre}»`);
    if (nombre) await this.cambiar(c, nombre, c.activa);
  }

  protected async cambiar(c: CategoriaGasto, nombre: string, activa: boolean): Promise<void> {
    try {
      await firstValueFrom(this.http.put(api(`/api/v1/gastos/categorias/${c.id}`), { nombre, activa }));
      this.categorias.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}

/** RF-CAJ-05, 06: gastos con filtros, su total y Excel. El vendedor ve los suyos; el Dueño, todos. */
@Component({
  selector: 'app-gastos',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, CurrencyPipe, DatePipe, MatButtonModule, MatDatepickerModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTableModule,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Gastos</h1>
      <div class="botones">
        <button mat-stroked-button (click)="excel()"><mat-icon>download</mat-icon> Excel</button>
        @if (puedeConfigurar) {
          <button mat-stroked-button (click)="categoriasGasto()"><mat-icon>category</mat-icon> Categorías</button>
        }
        <button mat-flat-button (click)="nuevo()" [disabled]="!categorias.value()"><mat-icon>add</mat-icon> Registrar gasto</button>
      </div>
    </div>
    <form class="fila-filtros" [formGroup]="filtros">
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
        <mat-label>Categoría</mat-label>
        <mat-select formControlName="categoriaGastoId">
          <mat-option [value]="null">Todas</mat-option>
          @for (c of categorias.value() ?? []; track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
        </mat-select>
      </mat-form-field>
    </form>
    @if (gastos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (gastos.error()) { <p class="negativo">{{ error(gastos.error()) }}</p> }
    @if (gastos.value(); as g) {
      <p class="total">Total: <strong>{{ g.total | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong> en {{ g.totalItems }} gastos</p>
    }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="gastos.value()?.items ?? []">
        <ng-container matColumnDef="fecha">
          <th mat-header-cell *matHeaderCellDef>Fecha</th>
          <td mat-cell *matCellDef="let g">{{ g.fecha | date: 'mediumDate' }}</td>
        </ng-container>
        <ng-container matColumnDef="categoria">
          <th mat-header-cell *matHeaderCellDef>Categoría</th>
          <td mat-cell *matCellDef="let g">{{ g.categoriaNombre }}</td>
        </ng-container>
        <ng-container matColumnDef="descripcion">
          <th mat-header-cell *matHeaderCellDef>Descripción</th>
          <td mat-cell *matCellDef="let g">{{ g.descripcion }} @if (g.estado === 'anulado') { <small class="negativo">(anulado)</small> }</td>
        </ng-container>
        <ng-container matColumnDef="metodo">
          <th mat-header-cell *matHeaderCellDef>Método</th>
          <td mat-cell *matCellDef="let g">{{ metodo(g.metodoPago) }} @if (g.sesionCajaId) { <small>· de la caja</small> }</td>
        </ng-container>
        <ng-container matColumnDef="quien">
          <th mat-header-cell *matHeaderCellDef>Registró</th>
          <td mat-cell *matCellDef="let g">{{ g.registradoPorNombre }}</td>
        </ng-container>
        <ng-container matColumnDef="valor">
          <th mat-header-cell *matHeaderCellDef class="numero">Valor</th>
          <td mat-cell *matCellDef="let g" class="numero">{{ g.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay gastos en estas fechas.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="gastos.value()?.totalItems ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .botones { display: flex; gap: 8px; flex-wrap: wrap; }
    .total { font: var(--mat-sys-title-small); }
    .mat-column-fecha, .mat-column-valor { white-space: nowrap; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Gastos {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  private readonly sesion = inject(Sesion);
  protected readonly puedeConfigurar = this.sesion.tiene('empresa.configurar');
  protected readonly error = mensajeError;
  protected readonly metodo = metodoPago;
  protected readonly columnas = ['fecha', 'categoria', 'descripcion', 'metodo', 'quien', 'valor'];
  protected readonly pagina = signal(0);

  /** Por defecto, el mes en curso. */
  protected readonly filtros = new FormGroup({
    desde: new FormControl<Date | null>(new Date(hoy().getFullYear(), hoy().getMonth(), 1)),
    hasta: new FormControl<Date | null>(hoy()),
    categoriaGastoId: new FormControl<string | null>(null),
  });
  private readonly valores = toSignal(
    this.filtros.valueChanges.pipe(startWith(null), debounceTime(300), map(() => this.filtros.getRawValue())),
    { initialValue: this.filtros.getRawValue() },
  );

  protected readonly categorias = rxResource({ stream: () => this.http.get<CategoriaGasto[]>(api('/api/v1/gastos/categorias')) });
  protected readonly gastos = rxResource({
    params: () => ({ ...this.valores(), pagina: this.pagina() }),
    stream: ({ params }) =>
      this.http.get<GastosPagina>(api('/api/v1/gastos'), {
        params: this.parametros().set('pagina', params.pagina + 1).set('tamano', 20),
      }),
  });

  constructor() {
    this.filtros.valueChanges.subscribe(() => this.pagina.set(0));
  }

  private parametros(): HttpParams {
    const f = this.filtros.getRawValue();
    let p = new HttpParams();
    if (f.desde) p = p.set('desde', fechaIso(new Date(f.desde)));
    if (f.hasta) p = p.set('hasta', fechaIso(new Date(f.hasta)));
    if (f.categoriaGastoId) p = p.set('categoriaGastoId', f.categoriaGastoId);
    return p;
  }

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected async nuevo(): Promise<void> {
    const ok = await firstValueFrom(
      this.dialogo
        .open<DialogoGasto, DatosGasto, boolean>(DialogoGasto, {
          data: { categorias: this.categorias.value() ?? [], puedeCrearCategoria: this.sesion.tiene('empresa.configurar') },
        })
        .afterClosed(),
    );
    if (!ok) return;
    this.avisos.ok('Gasto registrado.');
    this.gastos.reload();
    this.categorias.reload();
  }

  protected async categoriasGasto(): Promise<void> {
    await firstValueFrom(this.dialogo.open(DialogoCategoriasGasto).afterClosed());
    this.categorias.reload();
  }

  protected async excel(): Promise<void> {
    try {
      await descargar(this.http, '/api/v1/gastos/excel', this.parametros(), 'gastos.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
