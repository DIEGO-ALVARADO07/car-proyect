import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { catchError, debounceTime, map, of, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Pagina, SesionCaja, Usuario } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { metodoPago, tipoMovimiento } from '../../core/textos';

interface SesionResumen {
  id: string;
  cajaNombre: string;
  usuarioNombre: string;
  estado: 'abierta' | 'cerrada';
  abiertaEn: string;
  montoApertura: number;
  efectivoEsperado: number;
  cerradaEn: string | null;
  efectivoContado: number | null;
  diferencia: number | null;
}

/** RF-CAJ-04: cajas abiertas y cerradas con su arqueo. El vendedor ve las suyas; quien supervisa, todas. */
@Component({
  selector: 'app-historial-caja',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatDatepickerModule, MatFormFieldModule, MatIconModule,
    MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTableModule,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/caja" aria-label="Volver a mi caja"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Historial de cajas</h1>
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
        <mat-label>Estado</mat-label>
        <mat-select formControlName="estado">
          <mat-option [value]="null">Todas</mat-option>
          <mat-option value="abierta">Abiertas</mat-option>
          <mat-option value="cerrada">Cerradas</mat-option>
        </mat-select>
      </mat-form-field>
      @if ((usuarios.value() ?? []).length) {
        <mat-form-field>
          <mat-label>Usuario</mat-label>
          <mat-select formControlName="usuarioId">
            <mat-option [value]="null">Todos</mat-option>
            @for (u of usuarios.value(); track u.id) { <mat-option [value]="u.id">{{ u.nombre }}</mat-option> }
          </mat-select>
        </mat-form-field>
      }
    </form>
    @if (sesiones.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (sesiones.error()) { <p class="negativo">{{ error(sesiones.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="sesiones.value()?.items ?? []">
        <ng-container matColumnDef="abierta">
          <th mat-header-cell *matHeaderCellDef>Abierta</th>
          <td mat-cell *matCellDef="let s">{{ s.abiertaEn | date: 'd MMM, h:mm a' }}</td>
        </ng-container>
        <ng-container matColumnDef="usuario">
          <th mat-header-cell *matHeaderCellDef>Usuario</th>
          <td mat-cell *matCellDef="let s">{{ s.usuarioNombre }}<br /><small>{{ s.cajaNombre }}</small></td>
        </ng-container>
        <ng-container matColumnDef="cerrada">
          <th mat-header-cell *matHeaderCellDef>Cerrada</th>
          <td mat-cell *matCellDef="let s">{{ s.cerradaEn ? (s.cerradaEn | date: 'd MMM, h:mm a') : 'Abierta' }}</td>
        </ng-container>
        <ng-container matColumnDef="esperado">
          <th mat-header-cell *matHeaderCellDef class="numero">Esperado</th>
          <td mat-cell *matCellDef="let s" class="numero">{{ s.efectivoEsperado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
        </ng-container>
        <ng-container matColumnDef="contado">
          <th mat-header-cell *matHeaderCellDef class="numero">Contado</th>
          <td mat-cell *matCellDef="let s" class="numero">{{ s.efectivoContado !== null ? (s.efectivoContado | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '' }}</td>
        </ng-container>
        <ng-container matColumnDef="diferencia">
          <th mat-header-cell *matHeaderCellDef class="numero">Diferencia</th>
          <td mat-cell *matCellDef="let s" class="numero" [class.negativo]="(s.diferencia ?? 0) < 0" [class.positivo]="(s.diferencia ?? 0) > 0">
            {{ s.diferencia ? (s.diferencia | currency: 'COP' : 'symbol-narrow' : '1.0-0') : (s.estado === 'cerrada' ? 'Cuadró' : '') }}
          </td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay cajas con estos filtros.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="sesiones.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="pagina.set($event.pageIndex)" />
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; margin-bottom: 8px; }
    .encabezado h1 { margin: 0; }
    .mat-column-abierta, .mat-column-cerrada, .mat-column-esperado, .mat-column-contado, .mat-column-diferencia { white-space: nowrap; }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class HistorialCaja {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly columnas = ['abierta', 'usuario', 'cerrada', 'esperado', 'contado', 'diferencia'];
  protected readonly pagina = signal(0);
  protected readonly filtros = new FormGroup({
    desde: new FormControl<Date | null>(null),
    hasta: new FormControl<Date | null>(null),
    estado: new FormControl<string | null>(null),
    usuarioId: new FormControl<string | null>(null),
  });
  private readonly valores = toSignal(this.filtros.valueChanges.pipe(startWith(null), debounceTime(300), map(() => this.filtros.getRawValue())), {
    initialValue: this.filtros.getRawValue(),
  });

  /** El filtro por usuario solo para quien ve todas las cajas y puede listar usuarios. */
  protected readonly usuarios = rxResource({
    stream: () =>
      this.sesion.tiene('caja.supervisar') && this.sesion.tiene('usuarios.gestionar')
        ? this.http.get<Usuario[]>(api('/api/v1/usuarios')).pipe(catchError(() => of([] as Usuario[])))
        : of([] as Usuario[]),
  });

  protected readonly sesiones = rxResource({
    params: () => ({ ...this.valores(), pagina: this.pagina() }),
    stream: ({ params: f }) => {
      let p = new HttpParams().set('pagina', f.pagina + 1).set('tamano', 20);
      if (f.desde) p = p.set('desde', new Date(f.desde.getFullYear(), f.desde.getMonth(), f.desde.getDate()).toISOString());
      if (f.hasta) p = p.set('hasta', new Date(f.hasta.getFullYear(), f.hasta.getMonth(), f.hasta.getDate() + 1).toISOString());
      if (f.estado) p = p.set('estado', f.estado);
      if (f.usuarioId) p = p.set('usuarioId', f.usuarioId);
      return this.http.get<Pagina<SesionResumen>>(api('/api/v1/caja/sesiones'), { params: p });
    },
  });

  constructor() {
    this.filtros.valueChanges.subscribe(() => this.pagina.set(0));
  }

  protected abrir(s: SesionResumen): void {
    void this.router.navigate(['/caja/sesiones', s.id]);
  }
}

/** Una caja con su arqueo, los totales por método y el libro de movimientos (solo lectura). */
@Component({
  selector: 'app-detalle-sesion-caja',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatCardModule, MatIconModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/caja/historial" aria-label="Volver al historial"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Caja de {{ caja.value()?.usuarioNombre }}</h1>
    </div>
    @if (caja.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (caja.error()) { <p class="negativo">{{ error(caja.error()) }}</p> }
    @if (caja.value(); as s) {
      <p class="resumen">{{ s.cajaNombre }} · abierta {{ s.abiertaEn | date: 'medium' }} @if (s.cerradaEn) { · cerrada {{ s.cerradaEn | date: 'medium' }} } @else { · <strong>abierta</strong> }</p>
      <div class="tarjetas">
        <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Base</div><div class="valor">{{ s.montoApertura | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div></mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Efectivo esperado</div><div class="valor">{{ s.efectivoEsperado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div></mat-card-content></mat-card>
        @if (s.efectivoContado !== null) {
          <mat-card appearance="outlined"><mat-card-content>
            <div class="etiqueta">Contado</div>
            <div class="valor">{{ s.efectivoContado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
            @if (s.diferencia) {
              <small [class.negativo]="s.diferencia < 0" [class.positivo]="s.diferencia > 0">{{ s.diferencia < 0 ? 'Faltante' : 'Sobrante' }} {{ (s.diferencia < 0 ? -s.diferencia : s.diferencia) | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</small>
            } @else { <small>Cuadró</small> }
          </mat-card-content></mat-card>
        }
        @for (m of s.porMetodo; track m.metodoPago) {
          @if (m.metodoPago !== 'efectivo') {
            <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">{{ metodo(m.metodoPago) }}</div><div class="valor">{{ m.neto | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div></mat-card-content></mat-card>
          }
        }
      </div>
      @if (s.justificacion) { <p class="aviso">Justificación de la diferencia: {{ s.justificacion }}</p> }
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>Fecha</th><th>Movimiento</th><th>Detalle</th><th>Método</th><th class="numero">Valor</th></tr></thead>
          <tbody>
            @for (m of s.movimientos; track m.id) {
              <tr>
                <td>{{ m.fecha | date: 'd MMM, h:mm a' }}</td>
                <td>{{ tipo(m.tipo) }}</td>
                <td>{{ m.descripcion }}</td>
                <td>{{ metodo(m.metodoPago) }}</td>
                <td class="numero" [class.negativo]="m.valor < 0">{{ m.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
              </tr>
            } @empty { <tr><td colspan="5" class="vacio">Sin movimientos.</td></tr> }
          </tbody>
        </table>
      </div>
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .resumen { color: var(--mat-sys-on-surface-variant); }
    .aviso { padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; white-space: nowrap; }
    .tabla td:first-child { white-space: nowrap; }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 12px; }
  `,
})
export class DetalleSesionCaja {
  readonly id = input.required<string>();
  private readonly http = inject(HttpClient);
  protected readonly error = mensajeError;
  protected readonly metodo = metodoPago;
  protected readonly tipo = tipoMovimiento;

  protected readonly caja = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<SesionCaja>(api(`/api/v1/caja/sesiones/${params}`)),
  });
}
