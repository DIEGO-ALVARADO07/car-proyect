import { CurrencyPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { fechaIso, hoy } from '../../core/fechas';
import { OrdenCompra, Producto } from '../../core/modelos';
import { BuscadorProducto } from '../../compartido/buscador-producto';
import { SelectorProveedor } from '../../compartido/selector-proveedor';

interface LineaOrden {
  producto: Producto;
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
      <a mat-icon-button routerLink="/compras/ordenes" aria-label="Volver a las órdenes"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Orden de compra nueva</h1>
    </div>
    <mat-card appearance="outlined">
      <mat-card-content class="rejilla">
        <app-selector-proveedor [(valor)]="proveedorId" />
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
            @for (l of lineas(); track l.producto.id; let i = $index) {
              <tr>
                <td><strong>{{ l.producto.referencia }}</strong> {{ l.producto.nombre }}</td>
                <td class="numero">{{ l.producto.stock }}</td>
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
      <a mat-button routerLink="/compras/ordenes">Cancelar</a>
      <button mat-flat-button (click)="crear()" [disabled]="!proveedorId() || lineas().length === 0 || guardando()">Crear orden</button>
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

  protected agregar(p: Producto): void {
    if (this.lineas().some(l => l.producto.id === p.id)) return;
    this.lineas.update(ls => [...ls, { producto: p, cantidad: 1, costo: p.costo }]);
  }

  protected cambiar(i: number, campo: 'cantidad' | 'costo', e: Event): void {
    const texto = (e.target as HTMLInputElement).value;
    const valor = campo === 'costo' && texto === '' ? null : Math.max(campo === 'cantidad' ? 1 : 0, Number(texto) || 0);
    this.lineas.update(ls => ls.map((l, j) => (j === i ? { ...l, [campo]: valor } : l)));
  }

  protected quitar(i: number): void {
    this.lineas.update(ls => ls.filter((_, j) => j !== i));
  }

  protected async crear(): Promise<void> {
    this.guardando.set(true);
    try {
      const o = await firstValueFrom(
        this.http.post<OrdenCompra>(api('/api/v1/compras/ordenes'), {
          proveedorId: this.proveedorId(),
          fechaEsperada: this.fechaEsperada.value ? fechaIso(new Date(this.fechaEsperada.value)) : null,
          notas: this.notas.value.trim() || null,
          lineas: this.lineas().map(l => ({ productoId: l.producto.id, cantidad: l.cantidad, costoUnitario: l.costo })),
        }),
      );
      this.avisos.ok(`Orden ${o.numero} creada en borrador.`);
      await this.router.navigate(['/compras/ordenes', o.id]);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.guardando.set(false);
    }
  }
}
