import { CurrencyPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, of } from 'rxjs';
import { api } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { fechaIso, hoy } from '../../core/fechas';
import { OrdenCompra, Producto } from '../../core/modelos';
import { BuscadorProducto } from '../../compartido/buscador-producto';
import { SelectorProveedor } from '../../compartido/selector-proveedor';

interface LineaOrden {
  productoId: string;
  referencia: string;
  nombre: string | null;
  /** Desconocido al editar (la orden no lo trae). */
  stock: number | null;
  cantidad: number;
  costo: number | null;
}

/** Orden de compra hecha a mano a un proveedor; queda en borrador. */
@Component({
  selector: 'app-nueva-orden',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, MatButtonModule, MatCardModule, MatDatepickerModule, MatFormFieldModule, MatIconModule,
    MatInputModule, BuscadorProducto, SelectorProveedor,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button [routerLink]="id() ? ['/compras/ordenes', id()] : ['/compras/ordenes']" aria-label="Volver"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">{{ id() ? 'Editar la orden ' + (orden.value()?.numero ?? '') : 'Orden de compra nueva' }}</h1>
    </div>
    <mat-card appearance="outlined">
      <mat-card-content class="rejilla">
        <app-selector-proveedor [(valor)]="proveedorId" [deshabilitado]="!!id()" />
        <mat-form-field>
          <mat-label>Fecha esperada (opcional)</mat-label>
          <input matInput [matDatepicker]="selector" [formControl]="fechaEsperada" [min]="minimo" />
          <mat-datepicker-toggle matIconSuffix [for]="selector" />
          <mat-datepicker #selector />
        </mat-form-field>
        <mat-form-field class="completo">
          <mat-label>Notas (opcional)</mat-label>
          <input matInput [formControl]="notas" maxlength="500" />
        </mat-form-field>
      </mat-card-content>
    </mat-card>

    <h2 class="subtitulo">Productos</h2>
    <app-buscador-producto (elegido)="agregar($event)" />
    @if (lineas().length > 0) {
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>Producto</th><th class="numero">Stock</th><th class="numero">Cantidad</th><th class="numero">Costo unitario</th><th class="numero">Subtotal</th><th></th></tr></thead>
          <tbody>
            @for (l of lineas(); track l.productoId; let i = $index) {
              <tr>
                <td><strong>{{ l.referencia }}</strong> {{ l.nombre }}</td>
                <td class="numero">{{ l.stock ?? '' }}</td>
                <td class="numero"><input class="celda" type="number" min="1" [value]="l.cantidad" (change)="cambiar(i, 'cantidad', $event)" aria-label="Cantidad" /></td>
                <td class="numero"><input class="celda" type="number" min="0" [value]="l.costo ?? ''" (change)="cambiar(i, 'costo', $event)" aria-label="Costo unitario" /></td>
                <td class="numero">{{ (l.costo ?? 0) * l.cantidad | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                <td><button mat-icon-button (click)="quitar(i)" aria-label="Quitar"><mat-icon>delete</mat-icon></button></td>
              </tr>
            }
          </tbody>
          <tfoot><tr><td colspan="4" class="numero">Total estimado</td><td class="numero"><strong>{{ total() | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong></td><td></td></tr></tfoot>
        </table>
      </div>
    }
    <div class="acciones">
      <a mat-button [routerLink]="id() ? ['/compras/ordenes', id()] : ['/compras/ordenes']">Cancelar</a>
      <button mat-flat-button (click)="guardar()" [disabled]="!proveedorId() || lineas().length === 0 || guardando()">{{ id() ? 'Guardar cambios' : 'Crear orden' }}</button>
    </div>
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; margin-bottom: 16px; }
    .encabezado h1 { margin: 0; }
    .rejilla { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 8px 16px; padding-top: 8px; }
    .completo { grid-column: 1 / -1; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; }
    .celda { width: 100px; text-align: right; padding: 6px; font: inherit; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; background: transparent; color: inherit; }
    .acciones { display: flex; justify-content: flex-end; gap: 8px; margin-top: 16px; }
  `,
})
export class NuevaOrden {
  /** Con id se edita esa orden (solo en borrador). */
  readonly id = input<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly minimo = hoy();
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly fechaEsperada = new FormControl<Date | null>(null);
  protected readonly notas = new FormControl('', { nonNullable: true });
  protected readonly lineas = signal<LineaOrden[]>([]);
  protected readonly guardando = signal(false);
  protected readonly total = computed(() => this.lineas().reduce((s, l) => s + (l.costo ?? 0) * l.cantidad, 0));

  protected readonly orden = rxResource({
    params: () => this.id(),
    stream: ({ params }) => (params ? this.http.get<OrdenCompra>(api(`/api/v1/compras/ordenes/${params}`)) : of(undefined)),
  });

  constructor() {
    effect(() => {
      const o = this.orden.value();
      if (!o) return;
      this.proveedorId.set(o.proveedorId);
      this.fechaEsperada.setValue(o.fechaEsperada ? new Date(`${o.fechaEsperada}T00:00:00`) : null);
      this.notas.setValue(o.notas ?? '');
      this.lineas.set(
        o.lineas.map(l => ({
          productoId: l.productoId, referencia: l.referencia, nombre: l.nombre, stock: null, cantidad: l.cantidadPedida, costo: l.costoUnitario,
        })),
      );
    });
  }

  protected agregar(p: Producto): void {
    if (this.lineas().some(l => l.productoId === p.id)) return;
    this.lineas.update(ls => [...ls, { productoId: p.id, referencia: p.referencia, nombre: p.nombre, stock: p.stock, cantidad: 1, costo: p.costo }]);
  }

  protected cambiar(i: number, campo: 'cantidad' | 'costo', e: Event): void {
    const texto = (e.target as HTMLInputElement).value;
    const valor = campo === 'costo' && texto === '' ? null : Math.max(campo === 'cantidad' ? 1 : 0, Number(texto) || 0);
    this.lineas.update(ls => ls.map((l, j) => (j === i ? { ...l, [campo]: valor } : l)));
  }

  protected quitar(i: number): void {
    this.lineas.update(ls => ls.filter((_, j) => j !== i));
  }

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    const cuerpo = {
      fechaEsperada: this.fechaEsperada.value ? fechaIso(new Date(this.fechaEsperada.value)) : null,
      notas: this.notas.value.trim() || null,
      lineas: this.lineas().map(l => ({ productoId: l.productoId, cantidad: l.cantidad, costoUnitario: l.costo })),
    };
    try {
      const id = this.id();
      const o = id
        ? await firstValueFrom(this.http.put<OrdenCompra>(api(`/api/v1/compras/ordenes/${id}`), cuerpo))
        : await firstValueFrom(this.http.post<OrdenCompra>(api('/api/v1/compras/ordenes'), { ...cuerpo, proveedorId: this.proveedorId() }));
      this.avisos.ok(id ? 'Orden actualizada.' : `Orden ${o.numero} creada en borrador.`);
      await this.router.navigate(['/compras/ordenes', o.id]);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.guardando.set(false);
    }
  }
}
