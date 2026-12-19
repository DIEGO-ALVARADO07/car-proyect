import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { Faltante, GrupoFaltantes, OrdenCompra } from '../../core/modelos';
import { PestanasCompras } from './pestanas';

/** RF-COM-01 a 04: productos en o por debajo del mínimo, agrupados por proveedor, para pedir. */
@Component({
  selector: 'app-faltantes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DecimalPipe, MatButtonModule, MatCardModule, MatCheckboxModule, MatIconModule, MatProgressBarModule, PestanasCompras],
  template: `
    <h1 class="titulo-pagina">Compras</h1>
    <app-pestanas-compras />
    <div class="acciones">
      <span class="crece">{{ seleccionados().length }} productos seleccionados</span>
      <button mat-stroked-button (click)="excel()" [disabled]="seleccionados().length === 0"><mat-icon>download</mat-icon> Excel</button>
      <button mat-flat-button (click)="generar()" [disabled]="seleccionados().length === 0 || ocupado()"><mat-icon>shopping_cart</mat-icon> Generar órdenes</button>
    </div>
    @if (grupos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (grupos.error()) { <p class="negativo">{{ error(grupos.error()) }}</p> }

    @for (g of grupos.value() ?? []; track g.proveedorId ?? 'sin') {
      <mat-card appearance="outlined" class="grupo">
        <mat-card-header>
          <mat-card-title>{{ g.proveedorNombre }} @if (g.proveedorCodigo) { <small>({{ g.proveedorCodigo }})</small> }</mat-card-title>
          <mat-card-subtitle>{{ g.productos.length }} productos @if (g.costoEstimado) { · costo estimado {{ g.costoEstimado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} }</mat-card-subtitle>
        </mat-card-header>
        <mat-card-content>
          @if (!g.proveedorId) { <p class="nota">Sin proveedor asignado: asígnelo en el producto para poder pedirlo.</p> }
          <div class="tabla-ancha">
            <table class="tabla">
              <thead><tr><th></th><th>Producto</th><th>Ref. proveedor</th><th class="numero">Stock</th><th class="numero">Mínimo</th><th class="numero">Pedir</th></tr></thead>
              <tbody>
                @for (f of g.productos; track f.productoId) {
                  <tr>
                    <td><mat-checkbox [checked]="!!elegidos()[f.productoId]" [disabled]="!g.proveedorId" (change)="marcar(f, $event.checked)" [aria-label]="'Pedir ' + f.referencia" /></td>
                    <td><a [routerLink]="['/productos', f.productoId]">{{ f.referencia }}</a> {{ f.nombre }}</td>
                    <td>{{ f.referenciaProveedor }}</td>
                    <td class="numero negativo">{{ f.stockActual | number: '1.0-2' }}</td>
                    <td class="numero">{{ f.stockMinimo | number: '1.0-2' }}</td>
                    <td class="numero">
                      <input class="celda" type="number" min="1" [value]="elegidos()[f.productoId] ?? f.cantidadSugerida" [disabled]="!elegidos()[f.productoId]"
                        (change)="cantidad(f, $event)" [attr.aria-label]="'Cantidad de ' + f.referencia" />
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </mat-card-content>
      </mat-card>
    } @empty {
      @if (!grupos.isLoading()) { <p class="vacio">No hay faltantes: todo está por encima del stock mínimo.</p> }
    }
  `,
  styles: `
    .acciones { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; margin-bottom: 16px; }
    .crece { flex: 1; color: var(--mat-sys-on-surface-variant); }
    .grupo { margin-bottom: 16px; }
    mat-card-header { margin-bottom: 8px; }
    .nota { color: var(--mat-sys-on-surface-variant); }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 4px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; }
    .celda { width: 80px; text-align: right; padding: 6px; font: inherit; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; background: transparent; color: inherit; }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Faltantes {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly ocupado = signal(false);
  /** Producto → cantidad a pedir (solo los marcados). */
  protected readonly elegidos = signal<Record<string, number>>({});
  private readonly proveedorDe = new Map<string, string | null>();

  protected readonly grupos = rxResource({
    stream: () => this.http.get<GrupoFaltantes[]>(api('/api/v1/compras/faltantes'), { params: new HttpParams().set('agrupado', true) }),
  });

  protected readonly seleccionados = computed(() =>
    Object.entries(this.elegidos()).map(([productoId, cantidad]) => ({ productoId, cantidad, proveedorId: this.proveedorDe.get(productoId) ?? null })),
  );

  constructor() {
    // Al cargar, quedan marcados todos los que tienen proveedor, con la cantidad sugerida.
    let iniciado = false;
    effect(() => {
      const grupos = this.grupos.value();
      if (!grupos || iniciado) return;
      iniciado = true;
      const inicial: Record<string, number> = {};
      for (const g of grupos.filter(x => x.proveedorId)) {
        for (const f of g.productos) {
          this.proveedorDe.set(f.productoId, f.proveedorId);
          inicial[f.productoId] = f.cantidadSugerida || 1;
        }
      }
      this.elegidos.set(inicial);
    });
  }

  protected marcar(f: Faltante, marcado: boolean): void {
    this.proveedorDe.set(f.productoId, f.proveedorId);
    this.elegidos.update(x => {
      const copia = { ...x };
      if (marcado) copia[f.productoId] = f.cantidadSugerida || 1;
      else delete copia[f.productoId];
      return copia;
    });
  }

  protected cantidad(f: Faltante, e: Event): void {
    const valor = Math.max(1, Number((e.target as HTMLInputElement).value) || 1);
    this.elegidos.update(x => ({ ...x, [f.productoId]: valor }));
  }

  protected async generar(): Promise<void> {
    this.ocupado.set(true);
    try {
      const ordenes = await firstValueFrom(
        this.http.post<OrdenCompra[]>(api('/api/v1/compras/ordenes/desde-faltantes'), { productos: this.seleccionados() }),
      );
      this.avisos.ok(ordenes.length === 1 ? `Orden ${ordenes[0].numero} creada en borrador.` : `${ordenes.length} órdenes creadas en borrador.`);
      await this.router.navigate(ordenes.length === 1 ? ['/compras/ordenes', ordenes[0].id] : ['/compras/ordenes']);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async excel(): Promise<void> {
    try {
      await descargar(this.http, '/api/v1/compras/faltantes/excel', undefined, 'faltantes.xlsx', {
        productoIds: this.seleccionados().map(s => s.productoId),
      });
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
