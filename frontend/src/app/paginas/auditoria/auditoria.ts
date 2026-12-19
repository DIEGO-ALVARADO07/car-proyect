import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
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
import { RouterLink } from '@angular/router';
import { catchError, debounceTime, map, of, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { EmpresaAdmin, Pagina, RegistroAuditoria, Usuario } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { ENTIDADES_AUDITORIA, accionAuditoria, entidad } from '../../core/textos';

interface Cambio {
  campo: string;
  antes: string;
  despues: string;
}

/** Adónde llevar desde un registro de la bitácora, si la pantalla existe. */
function rutaDe(r: RegistroAuditoria): unknown[] | null {
  if (!r.entidadId) return null;
  switch (r.entidad) {
    case 'productos': return ['/productos', r.entidadId];
    case 'ventas': return ['/ventas', r.entidadId];
    case 'creditos': return ['/cartera', r.entidadId];
    case 'clientes': return ['/clientes', r.entidadId];
    case 'ordenes_compra': return ['/compras/ordenes', r.entidadId];
    case 'recepciones': return ['/compras/recepciones', r.entidadId];
    case 'conteos_inventario': return ['/inventario/conteos', r.entidadId];
    case 'importaciones': return ['/importaciones', r.entidadId];
    default: return null;
  }
}

/** Campos técnicos que no le dicen nada al Dueño. */
const OCULTOS = new Set(['id', 'tenantId', 'actualizadoEn', 'creadoEn', 'rowVersion', 'xmin']);

/** "precioVenta" o "precio_venta" → "precio venta". */
function nombreCampo(campo: string): string {
  return campo.replace(/_/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
}

function texto(valor: unknown): string {
  if (valor === null || valor === undefined) return '—';
  if (typeof valor === 'object') return JSON.stringify(valor);
  return String(valor);
}

/** RF-AUD-02: quién hizo qué, cuándo y desde dónde, con los valores antes y después. No se edita ni se borra. */
@Component({
  selector: 'app-auditoria',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, DatePipe, MatButtonModule, MatDatepickerModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatPaginatorModule, MatProgressBarModule, MatSelectModule,
  ],
  template: `
    <h1 class="titulo-pagina">{{ global() ? 'Auditoría de todas las empresas' : 'Auditoría' }}</h1>
    <p class="nota">Cada cambio queda registrado en el mismo momento en que se hace y no se puede modificar ni borrar.</p>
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
      @if (global()) {
        <mat-form-field>
          <mat-label>Empresa</mat-label>
          <mat-select formControlName="tenantId">
            <mat-option [value]="null">Todas</mat-option>
            @for (e of empresas.value() ?? []; track e.id) { <mat-option [value]="e.id">{{ e.nombreComercial }}</mat-option> }
          </mat-select>
        </mat-form-field>
      }
      @if ((usuarios.value() ?? []).length) {
        <mat-form-field>
          <mat-label>Usuario</mat-label>
          <mat-select formControlName="usuarioId">
            <mat-option [value]="null">Todos</mat-option>
            @for (u of usuarios.value(); track u.id) { <mat-option [value]="u.id">{{ u.nombre }}</mat-option> }
          </mat-select>
        </mat-form-field>
      }
      <mat-form-field>
        <mat-label>Qué</mat-label>
        <mat-select formControlName="entidad">
          <mat-option [value]="null">Todo</mat-option>
          @for (e of entidades; track e[0]) { <mat-option [value]="e[0]">{{ e[1] }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Acción</mat-label>
        <mat-select formControlName="accion">
          <mat-option [value]="null">Todas</mat-option>
          <mat-option value="crear">Creó</mat-option>
          <mat-option value="modificar">Modificó</mat-option>
          <mat-option value="eliminar">Eliminó</mat-option>
        </mat-select>
      </mat-form-field>
    </form>
    @if (registros.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (registros.error()) { <p class="negativo">{{ error(registros.error()) }}</p> }

    @for (r of registros.value()?.items ?? []; track r.id) {
      <div class="registro">
        <button class="cabeza" type="button" (click)="alternar(r.id)" [attr.aria-expanded]="abierto() === r.id">
          <span class="fecha">{{ r.fecha | date: 'd MMM y, h:mm:ss a' }}</span>
          <span class="quien">{{ r.usuarioNombre ?? 'Sistema' }} @if (r.impersonadoPor) { <small>(soporte)</small> }
            @if (global() && r.tenantId) { <br /><small>{{ nombreEmpresa(r.tenantId) }}</small> }</span>
          <span class="que"><strong>{{ accion(r.accion) }}</strong> {{ nombreEntidad(r.entidad).toLowerCase() }}</span>
          <mat-icon>{{ abierto() === r.id ? 'expand_less' : 'expand_more' }}</mat-icon>
        </button>
        @if (abierto() === r.id) {
          <div class="detalle">
            <p>
              @if (r.ip) { Desde la IP {{ r.ip }}. }
              @if (!global() && ruta(r); as destino) { <a [routerLink]="destino">Ver {{ nombreEntidad(r.entidad).toLowerCase() }}</a> }
            </p>
            @if (cambios(r); as cs) {
              @if (cs.length) {
                <table class="cambios">
                  <thead><tr><th>Campo</th>@if (r.valoresAnteriores) {<th>Antes</th>}<th>{{ r.valoresAnteriores ? 'Después' : 'Valor' }}</th></tr></thead>
                  <tbody>
                    @for (c of cs; track c.campo) {
                      <tr><td>{{ c.campo }}</td>@if (r.valoresAnteriores) {<td class="antes">{{ c.antes }}</td>}<td>{{ c.despues }}</td></tr>
                    }
                  </tbody>
                </table>
              } @else { <p class="nota">Sin valores registrados.</p> }
            }
          </div>
        }
      </div>
    } @empty {
      @if (!registros.isLoading()) { <p class="vacio">No hay registros con estos filtros.</p> }
    }
    <mat-paginator [length]="registros.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="30" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .nota { color: var(--mat-sys-on-surface-variant); }
    .registro { border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .cabeza { display: flex; gap: 16px; align-items: center; width: 100%; padding: 10px 4px; background: none; border: 0; text-align: left; cursor: pointer; font: inherit; color: inherit; flex-wrap: wrap; }
    .cabeza:hover { background: var(--mat-sys-surface-container-high); }
    .fecha { width: 190px; color: var(--mat-sys-on-surface-variant); white-space: nowrap; }
    .quien { width: 160px; }
    .que { flex: 1; min-width: 200px; }
    .detalle { padding: 0 8px 12px 12px; }
    .cambios { border-collapse: collapse; font-size: 13px; }
    .cambios th, .cambios td { padding: 4px 10px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; vertical-align: top; max-width: 360px; word-break: break-word; }
    .antes { color: var(--mat-sys-on-surface-variant); text-decoration: line-through; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Auditoria {
  /** Desde la ruta del Super Admin: todas las empresas, con filtro por empresa. */
  readonly global = input(false);

  private readonly http = inject(HttpClient);
  private readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly entidades = ENTIDADES_AUDITORIA;
  protected readonly accion = accionAuditoria;
  protected readonly nombreEntidad = entidad;
  protected readonly ruta = rutaDe;
  protected readonly pagina = signal(0);
  protected readonly abierto = signal<string | null>(null);

  protected readonly filtros = new FormGroup({
    desde: new FormControl<Date | null>(null),
    hasta: new FormControl<Date | null>(null),
    usuarioId: new FormControl<string | null>(null),
    entidad: new FormControl<string | null>(null),
    accion: new FormControl<string | null>(null),
    tenantId: new FormControl<string | null>(null),
  });
  private readonly valores = toSignal(
    this.filtros.valueChanges.pipe(startWith(null), debounceTime(300), map(() => this.filtros.getRawValue())),
    { initialValue: this.filtros.getRawValue() },
  );

  /** La lista de usuarios solo la puede pedir quien los gestiona; sin ese permiso no hay filtro por usuario. */
  protected readonly usuarios = rxResource({
    stream: () =>
      this.sesion.tiene('usuarios.gestionar')
        ? this.http.get<Usuario[]>(api('/api/v1/usuarios')).pipe(catchError(() => of([] as Usuario[])))
        : of([] as Usuario[]),
  });

  protected readonly empresas = rxResource({
    params: () => this.global() || undefined,
    stream: () => this.http.get<EmpresaAdmin[]>(api('/api/v1/admin/empresas')).pipe(catchError(() => of([] as EmpresaAdmin[]))),
  });

  protected readonly registros = rxResource({
    params: () => ({ ...this.valores(), pagina: this.pagina(), global: this.global() }),
    stream: ({ params: f }) => {
      let p = new HttpParams().set('pagina', f.pagina + 1).set('tamano', 30);
      if (f.desde) p = p.set('desde', new Date(f.desde.getFullYear(), f.desde.getMonth(), f.desde.getDate()).toISOString());
      if (f.hasta) p = p.set('hasta', new Date(f.hasta.getFullYear(), f.hasta.getMonth(), f.hasta.getDate() + 1).toISOString());
      if (f.usuarioId) p = p.set('usuarioId', f.usuarioId);
      if (f.entidad) p = p.set('entidad', f.entidad);
      if (f.accion) p = p.set('accion', f.accion);
      if (f.global && f.tenantId) p = p.set('tenantId', f.tenantId);
      return this.http.get<Pagina<RegistroAuditoria>>(api(f.global ? '/api/v1/admin/auditoria' : '/api/v1/auditoria'), { params: p });
    },
  });

  constructor() {
    this.filtros.valueChanges.subscribe(() => this.pagina.set(0));
  }

  protected nombreEmpresa(id: string): string {
    return this.empresas.value()?.find(e => e.id === id)?.nombreComercial ?? '';
  }

  protected alternar(id: string): void {
    this.abierto.set(this.abierto() === id ? null : id);
  }

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  /** Al modificar, solo los campos que cambiaron; al crear, todos los valores. */
  protected cambios(r: RegistroAuditoria): Cambio[] {
    const antes = r.valoresAnteriores ?? {};
    const despues = r.valoresNuevos ?? {};
    const campos = [...new Set([...Object.keys(antes), ...Object.keys(despues)])].filter(c => !OCULTOS.has(c));
    return campos
      .filter(c => !r.valoresAnteriores || JSON.stringify(antes[c]) !== JSON.stringify(despues[c]))
      .map(c => ({ campo: nombreCampo(c), antes: texto(antes[c]), despues: texto(despues[c]) }));
  }
}
