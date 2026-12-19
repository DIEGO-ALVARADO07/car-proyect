import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatCardModule } from '@angular/material/card';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { Existencias, MovimientoInventario, Pagina, PlantillaCatalogo, ProductoDetalle } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { MOVIMIENTOS_INVENTARIO, campoFaltante } from '../../core/textos';
import { SelectorProveedor } from '../../compartido/selector-proveedor';
import { Compatibilidades, HistorialPrecios } from './secciones-producto';

interface ProveedorDelProducto {
  proveedorId: string;
  proveedorCodigo: string | null;
  proveedorNombre: string;
  proveedorActivo: boolean;
  referenciaProveedor: string | null;
  costo: number | null;
  esPrincipal: boolean;
  tiempoEntregaDias: number | null;
}

interface DatosAjuste {
  existencias: Existencias;
}

/** RF-INV-05: ajuste manual con motivo: la cantidad que hay de verdad, o la diferencia. */
@Component({
  selector: 'app-dialogo-ajuste',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, DecimalPipe, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonToggleModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Ajustar el stock</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="ajuste" class="formulario" (ngSubmit)="guardar()">
        @if (datos.existencias.sucursales.length > 1) {
          <mat-form-field>
            <mat-label>Sucursal</mat-label>
            <mat-select formControlName="sucursalId">
              @for (s of datos.existencias.sucursales; track s.sucursalId) {
                <mat-option [value]="s.sucursalId">{{ s.sucursalNombre }} ({{ s.cantidad | number: '1.0-2' }})</mat-option>
              }
            </mat-select>
          </mat-form-field>
        } @else {
          <p>Stock actual: <strong>{{ datos.existencias.total | number: '1.0-2' }} {{ datos.existencias.unidadMedida }}</strong></p>
        }
        <mat-button-toggle-group formControlName="modo" aria-label="Cómo ajustar">
          <mat-button-toggle value="final">Hay en total</mat-button-toggle>
          <mat-button-toggle value="diferencia">Sumar o restar</mat-button-toggle>
        </mat-button-toggle-group>
        <mat-form-field>
          <mat-label>{{ form.value.modo === 'final' ? 'Cantidad que hay' : 'Diferencia (negativa para restar)' }}</mat-label>
          <input matInput type="number" formControlName="valor" required />
        </mat-form-field>
        <mat-form-field>
          <mat-label>Motivo</mat-label>
          <input matInput formControlName="motivo" maxlength="300" placeholder="Ej.: producto dañado, error de conteo" required />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="ajuste" type="submit" [disabled]="form.invalid">Ajustar</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; min-width: min(380px, 80vw); }`,
})
export class DialogoAjuste {
  protected readonly datos = inject<DatosAjuste>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoAjuste>);
  protected readonly form = inject(FormBuilder).group({
    sucursalId: [this.datos.existencias.sucursales.find(s => s.esPrincipal)?.sucursalId ?? null],
    modo: ['final'],
    valor: [null as number | null, Validators.required],
    motivo: ['', [Validators.required, Validators.pattern(/\S/)]],
  });

  protected guardar(): void {
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    this.ref.close({
      productoId: this.datos.existencias.productoId,
      sucursalId: v.sucursalId,
      cantidadFinal: v.modo === 'final' ? Number(v.valor) : null,
      diferencia: v.modo === 'diferencia' ? Number(v.valor) : null,
      motivo: v.motivo!.trim(),
    });
  }
}

interface DatosProveedorProducto {
  actual?: ProveedorDelProducto;
  verCostos: boolean;
  /** Proveedores que manejan la marca del producto y aún no lo surten. */
  sugeridos?: { id: string; codigo: string | null; nombre: string }[];
}

/** Agregar o cambiar un proveedor del producto: su referencia, costo, si es el principal y cuánto tarda en traerlo. */
@Component({
  selector: 'app-dialogo-proveedor-producto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, MatButtonModule, SelectorProveedor],
  template: `
    <h2 mat-dialog-title>{{ datos.actual ? 'Proveedor ' + datos.actual.proveedorNombre : 'Agregar proveedor' }}</h2>
    <mat-dialog-content class="formulario">
      @if (!datos.actual) {
        <app-selector-proveedor [(valor)]="proveedorId" />
        @if (datos.sugeridos?.length) {
          <p class="sugeridos">Manejan esta marca:
            @for (s of datos.sugeridos; track s.id) {
              <button mat-stroked-button type="button" (click)="proveedorId.set(s.id)">{{ s.nombre }}</button>
            }
          </p>
        }
      }
      <form [formGroup]="form" id="proveedor-producto" (ngSubmit)="guardar()" class="formulario">
        <mat-form-field>
          <mat-label>Referencia del proveedor</mat-label>
          <input matInput formControlName="referenciaProveedor" />
          <mat-hint>Como aparece en su factura</mat-hint>
        </mat-form-field>
        @if (datos.verCostos) {
          <mat-form-field>
            <mat-label>Costo con este proveedor</mat-label>
            <input matInput type="number" min="0" formControlName="costo" />
          </mat-form-field>
        }
        <mat-form-field>
          <mat-label>Días que tarda en entregar</mat-label>
          <input matInput type="number" min="0" formControlName="tiempoEntregaDias" />
        </mat-form-field>
        <mat-checkbox formControlName="esPrincipal">Es el proveedor principal (a quien se le pide)</mat-checkbox>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="proveedor-producto" type="submit" [disabled]="!proveedorId()">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: flex; flex-direction: column; gap: 12px; min-width: min(400px, 80vw); }
    .sugeridos { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; margin: 0; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class DialogoProveedorProducto {
  protected readonly datos = inject<DatosProveedorProducto>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoProveedorProducto>);
  protected readonly proveedorId = signal<string | null>(this.datos.actual?.proveedorId ?? null);
  protected readonly form = inject(FormBuilder).group({
    referenciaProveedor: [this.datos.actual?.referenciaProveedor ?? ''],
    costo: [this.datos.actual?.costo ?? (null as number | null)],
    tiempoEntregaDias: [this.datos.actual?.tiempoEntregaDias ?? (null as number | null)],
    esPrincipal: [this.datos.actual?.esPrincipal ?? true],
  });

  protected guardar(): void {
    if (!this.proveedorId()) return;
    const v = this.form.getRawValue();
    this.ref.close({
      proveedorId: this.proveedorId(),
      cuerpo: {
        referenciaProveedor: v.referenciaProveedor?.trim() || null,
        costo: this.datos.verCostos ? v.costo : null,
        tiempoEntregaDias: v.tiempoEntregaDias,
        esPrincipal: v.esPrincipal,
      },
    });
  }
}

/** Ficha del producto: datos, stock por sucursal y kardex (RF-CAT-04, RF-INV-01 a 05). */
@Component({
  selector: 'app-detalle-producto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatCardModule, MatIconModule, MatPaginatorModule,
    MatProgressBarModule, MatSelectModule, Compatibilidades, HistorialPrecios,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/productos" aria-label="Volver a los productos"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">{{ producto.value()?.referencia }} <span class="nombre">{{ producto.value()?.nombre }}</span></h1>
    </div>
    @if (producto.isLoading() && !producto.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (producto.error()) { <p class="negativo">{{ error(producto.error()) }}</p> }

    @if (producto.value(); as p) {
      <div class="acciones">
        @if (sesion.tiene('productos.gestionar')) {
          <a mat-flat-button [routerLink]="['/productos', p.id, 'editar']"><mat-icon>edit</mat-icon> Editar</a>
        }
        @if (sesion.tiene('inventario.ajustar') && existencias.value()) {
          <button mat-stroked-button (click)="ajustar()"><mat-icon>tune</mat-icon> Ajustar stock</button>
        }
        @if (sesion.tiene('productos.gestionar')) {
          @if (p.estado === 'inactivo') {
            <button mat-stroked-button (click)="cambiarEstado(p, 'activar')"><mat-icon>check_circle</mat-icon> Reactivar</button>
          } @else {
            <button mat-stroked-button (click)="cambiarEstado(p, 'inactivar')"><mat-icon>block</mat-icon> Inactivar</button>
          }
        }
      </div>

      @if (p.estado === 'pendiente') {
        <p class="aviso">Pendiente: no se puede vender hasta completar {{ faltan(p) }}.</p>
      } @else if (p.estado === 'inactivo') {
        <p class="aviso">Inactivo: no aparece para vender.</p>
      }

      <div class="tarjetas">
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Stock</div>
          <div class="valor" [class.negativo]="p.stock <= p.stockMinimo">{{ p.stock | number: '1.0-2' }} {{ p.unidadMedida }}</div>
          <small>mínimo {{ p.stockMinimo | number: '1.0-2' }} @if (p.stockMaximo) { · máximo {{ p.stockMaximo | number: '1.0-2' }} }</small>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Precio de venta</div>
          <div class="valor">{{ p.precioVenta !== null ? (p.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '—' }}</div>
        </mat-card-content></mat-card>
        @if (p.costo !== null) {
          <mat-card appearance="outlined"><mat-card-content>
            <div class="etiqueta">Costo</div>
            <div class="valor">{{ p.costo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
            @if (p.margenPct !== null) { <small>margen {{ p.margenPct | number: '1.0-1' }}%</small> }
          </mat-card-content></mat-card>
        }
      </div>

      <mat-card appearance="outlined" class="datos">
        <mat-card-content>
          <dl>
            <dt>Categoría</dt><dd>{{ p.categoriaNombre ?? '—' }}</dd>
            <dt>Marca</dt><dd>{{ p.marcaNombre ?? '—' }}</dd>
            <dt>Ubicación</dt><dd>{{ p.ubicacion ?? '—' }}</dd>
            <dt>Proveedor principal</dt><dd>{{ p.proveedorPrincipalNombre ?? '—' }}</dd>
            @if (p.descripcion) { <dt>Descripción</dt><dd>{{ p.descripcion }}</dd> }
            @for (a of atributos(); track a.clave) { <dt>{{ a.clave }}</dt><dd>{{ a.valor }}</dd> }
          </dl>
          @if ((existencias.value()?.sucursales ?? []).length > 1) {
            <h3>Por sucursal</h3>
            @for (s of existencias.value()!.sucursales; track s.sucursalId) {
              <div>{{ s.sucursalNombre }}: <strong>{{ s.cantidad | number: '1.0-2' }}</strong></div>
            }
          }
        </mat-card-content>
      </mat-card>

      <div class="titulo-kardex">
        <h2 class="subtitulo">Proveedores</h2>
        @if (sesion.tiene('productos.gestionar')) {
          <button mat-stroked-button (click)="proveedor(p)"><mat-icon>add</mat-icon> Agregar proveedor</button>
        }
      </div>
      @for (pr of proveedores.value() ?? []; track pr.proveedorId) {
        <div class="proveedor">
          <div class="crece">
            <strong>{{ pr.proveedorNombre }}</strong> @if (pr.esPrincipal) { <span class="principal">principal</span> }
            <br /><small>
              @if (pr.referenciaProveedor) { ref. {{ pr.referenciaProveedor }} · }
              @if (pr.costo !== null) { costo {{ pr.costo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} · }
              @if (pr.tiempoEntregaDias !== null) { entrega en {{ pr.tiempoEntregaDias }} días }
            </small>
          </div>
          @if (sesion.tiene('productos.gestionar')) {
            <button mat-icon-button (click)="proveedor(p, pr)" aria-label="Editar el proveedor"><mat-icon>edit</mat-icon></button>
            <button mat-icon-button (click)="quitarProveedor(p, pr)" aria-label="Quitar el proveedor"><mat-icon>delete</mat-icon></button>
          }
        </div>
      } @empty {
        <p class="vacio-texto">Sin proveedores: no aparecerá en las órdenes de compra.</p>
      }

      @if (plantilla.value()?.usaCompatibilidad) {
        <app-compatibilidades [productoId]="p.id" [puedeGestionar]="sesion.tiene('productos.gestionar')" />
      }
      @if (sesion.tiene('productos.ver_costos')) {
        <app-historial-precios [productoId]="p.id" />
      }

      <div class="titulo-kardex">
        <h2 class="subtitulo">Kardex</h2>
        <mat-form-field subscriptSizing="dynamic" class="filtro">
          <mat-label>Movimiento</mat-label>
          <mat-select [value]="tipo()" (selectionChange)="tipo.set($event.value); pagina.set(0)">
            <mat-option value="">Todos</mat-option>
            @for (t of tipos; track t[0]) { <mat-option [value]="t[0]">{{ t[1] }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <button mat-stroked-button (click)="excel(p)"><mat-icon>download</mat-icon> Excel</button>
      </div>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>Fecha</th><th>Movimiento</th><th>Detalle</th><th class="numero">Cantidad</th><th class="numero">Saldo</th>@if (p.costo !== null) {<th class="numero">Costo</th>}</tr></thead>
          <tbody>
            @for (m of kardex.value()?.items ?? []; track m.id) {
              <tr>
                <td>{{ m.fecha | date: 'd MMM y, h:mm a' }}</td>
                <td>{{ movimientos[m.tipo] ?? m.tipo }}</td>
                <td>{{ m.motivo ?? m.documentoTipo ?? '' }} @if ((existencias.value()?.sucursales ?? []).length > 1) { <small>· {{ m.sucursalNombre }}</small> }</td>
                <td class="numero" [class.positivo]="m.cantidad > 0" [class.negativo]="m.cantidad < 0">{{ m.cantidad > 0 ? '+' : '' }}{{ m.cantidad | number: '1.0-2' }}</td>
                <td class="numero">{{ m.saldoResultante | number: '1.0-2' }}</td>
                @if (p.costo !== null) { <td class="numero">{{ m.costoUnitario !== null ? (m.costoUnitario | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '' }}</td> }
              </tr>
            } @empty {
              <tr><td colspan="6" class="vacio">Sin movimientos.</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="kardex.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="paginar($event)" />
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .nombre { font-weight: 400; color: var(--mat-sys-on-surface-variant); }
    .acciones { display: flex; flex-wrap: wrap; gap: 8px; margin: 16px 0; }
    .aviso { padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); }
    .datos dl { display: grid; grid-template-columns: auto 1fr; gap: 6px 16px; margin: 0; }
    .datos dt { color: var(--mat-sys-on-surface-variant); }
    .datos dd { margin: 0; }
    .datos h3 { font: var(--mat-sys-title-small); margin: 16px 0 4px; }
    .titulo-kardex { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; margin: 24px 0 8px; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 0; flex: 1; }
    .filtro { width: 200px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .tabla td:first-child { white-space: nowrap; }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 16px; }
    .vacio-texto { color: var(--mat-sys-on-surface-variant); }
    .proveedor { display: flex; align-items: center; gap: 8px; padding: 8px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .crece { flex: 1; }
    .principal { font: var(--mat-sys-label-small); padding: 2px 8px; border-radius: 8px; background: var(--mat-sys-primary-container); color: var(--mat-sys-on-primary-container); }
    small { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class DetalleProducto {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly movimientos = MOVIMIENTOS_INVENTARIO;
  protected readonly tipos = Object.entries(MOVIMIENTOS_INVENTARIO);
  protected readonly tipo = signal('');
  protected readonly pagina = signal(0);

  protected readonly producto = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<ProductoDetalle>(api(`/api/v1/productos/${params}`)),
  });
  protected readonly existencias = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Existencias>(api(`/api/v1/productos/${params}/existencias`)),
  });
  protected readonly kardex = rxResource({
    params: () => ({ id: this.id(), tipo: this.tipo(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 20);
      if (params.tipo) p = p.set('tipo', params.tipo);
      return this.http.get<Pagina<MovimientoInventario>>(api(`/api/v1/productos/${params.id}/kardex`), { params: p });
    },
  });

  protected readonly proveedores = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<ProveedorDelProducto[]>(api(`/api/v1/productos/${params}/proveedores`)),
  });
  protected readonly plantilla = rxResource({ stream: () => this.http.get<PlantillaCatalogo>(api('/api/v1/catalogo/plantilla')) });

  /** Atributos con la etiqueta de la plantilla ("Referencia OEM"), no la clave interna. */
  protected readonly atributos = computed(() =>
    Object.entries(this.producto.value()?.atributos ?? {}).map(([clave, valor]) => ({
      clave: this.plantilla.value()?.atributos.find(a => a.clave === clave)?.etiqueta ?? clave,
      valor: Array.isArray(valor) ? valor.join(', ') : typeof valor === 'boolean' ? (valor ? 'Sí' : 'No') : String(valor),
    })),
  );

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected faltan(p: ProductoDetalle): string {
    return p.camposFaltantes.map(campoFaltante).join(', ');
  }

  protected async ajustar(): Promise<void> {
    const r = await firstValueFrom(
      this.dialogo.open(DialogoAjuste, { data: { existencias: this.existencias.value()! } satisfies DatosAjuste }).afterClosed(),
    );
    if (!r) return;
    try {
      await firstValueFrom(this.http.post(api('/api/v1/inventario/ajustes'), r));
      this.avisos.ok('Stock ajustado.');
      this.producto.reload();
      this.existencias.reload();
      this.kardex.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async proveedor(p: ProductoDetalle, actual?: ProveedorDelProducto): Promise<void> {
    const sugeridos = actual
      ? []
      : await firstValueFrom(this.http.get<{ id: string; codigo: string | null; nombre: string }[]>(api(`/api/v1/productos/${p.id}/proveedores/sugeridos`))).catch(() => []);
    const r = await firstValueFrom(
      this.dialogo
        .open(DialogoProveedorProducto, { data: { actual, verCostos: this.sesion.tiene('productos.ver_costos'), sugeridos } satisfies DatosProveedorProducto })
        .afterClosed(),
    );
    if (!r) return;
    try {
      await firstValueFrom(this.http.put(api(`/api/v1/productos/${p.id}/proveedores/${r.proveedorId}`), r.cuerpo));
      this.avisos.ok('Proveedor guardado.');
      this.proveedores.reload();
      this.producto.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async quitarProveedor(p: ProductoDetalle, pr: ProveedorDelProducto): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(api(`/api/v1/productos/${p.id}/proveedores/${pr.proveedorId}`)));
      this.avisos.ok('Proveedor quitado.');
      this.proveedores.reload();
      this.producto.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async cambiarEstado(p: ProductoDetalle, accion: 'activar' | 'inactivar'): Promise<void> {
    try {
      this.producto.set(await firstValueFrom(this.http.post<ProductoDetalle>(api(`/api/v1/productos/${p.id}/${accion}`), {})));
      this.avisos.ok(accion === 'activar' ? 'Producto reactivado.' : 'Producto inactivado.');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async excel(p: ProductoDetalle): Promise<void> {
    try {
      const params = this.tipo() ? new HttpParams().set('tipo', this.tipo()) : undefined;
      await descargar(this.http, `/api/v1/productos/${p.id}/kardex/excel`, params, `kardex-${p.referencia}.xlsx`);
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
