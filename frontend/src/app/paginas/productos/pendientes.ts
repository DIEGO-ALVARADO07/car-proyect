import { CurrencyPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Categoria, Marca, Pagina, Producto, Proveedor, ResumenPendientes } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { campoFaltante } from '../../core/textos';

/** RF-IMP-04, RF-CAT-02: bandeja de productos pendientes; lo que se llene se aplica a todos los marcados. */
@Component({
  selector: 'app-pendientes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, MatButtonModule, MatCardModule, MatCheckboxModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/productos" aria-label="Volver a los productos"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Productos pendientes</h1>
    </div>
    @if (resumen.value(); as r) {
      <p class="resumen">
        {{ r.total }} productos no se pueden vender todavía.
        @for (c of camposResumen(); track c.campo) { <span class="chip">{{ c.cantidad }} sin {{ c.texto }}</span> }
      </p>
    }

    <mat-card appearance="outlined" class="completar">
      <mat-card-content>
        <p><strong>{{ marcados().length }}</strong> marcados. Lo que llene se aplica a todos; lo que deje vacío no cambia.</p>
        <form [formGroup]="form" class="rejilla" (ngSubmit)="completar()">
          <mat-form-field>
            <mat-label>Nombre</mat-label>
            <input matInput formControlName="nombre" [readonly]="marcados().length !== 1" />
            <mat-hint>{{ marcados().length === 1 ? '' : 'Solo con un producto marcado' }}</mat-hint>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Categoría</mat-label>
            <mat-select formControlName="categoriaId">
              <mat-option [value]="null">Sin cambiar</mat-option>
              @for (c of categorias.value() ?? []; track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Marca</mat-label>
            <mat-select formControlName="marcaId">
              <mat-option [value]="null">Sin cambiar</mat-option>
              @for (m of marcas.value() ?? []; track m.id) { <mat-option [value]="m.id">{{ m.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Proveedor</mat-label>
            <mat-select formControlName="proveedorId">
              <mat-option [value]="null">Sin cambiar</mat-option>
              @for (p of proveedores.value() ?? []; track p.id) { <mat-option [value]="p.id">{{ p.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field><mat-label>Precio de venta</mat-label><input matInput type="number" min="0" formControlName="precioVenta" /></mat-form-field>
          @if (verCostos) {
            <mat-form-field><mat-label>Costo</mat-label><input matInput type="number" min="0" formControlName="costo" /></mat-form-field>
          }
          <div class="boton">
            <button mat-flat-button type="submit" [disabled]="marcados().length === 0 || !algoLleno() || ocupado()">Aplicar a los marcados</button>
          </div>
        </form>
      </mat-card-content>
    </mat-card>

    @if (productos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (productos.error()) { <p class="negativo">{{ error(productos.error()) }}</p> }
    <div class="tabla-ancha">
      <table class="tabla">
        <thead>
          <tr>
            <th><mat-checkbox [checked]="todosMarcados()" [indeterminate]="marcados().length > 0 && !todosMarcados()" (change)="marcarTodos($event.checked)" aria-label="Marcar todos" /></th>
            <th>Referencia</th><th>Nombre</th><th>Categoría</th><th class="numero">Precio</th><th class="numero">Stock</th><th>Le falta</th>
          </tr>
        </thead>
        <tbody>
          @for (p of productos.value()?.items ?? []; track p.id) {
            <tr>
              <td><mat-checkbox [checked]="seleccion().has(p.id)" (change)="marcar(p.id, $event.checked)" [aria-label]="'Marcar ' + p.referencia" /></td>
              <td><a [routerLink]="['/productos', p.id]">{{ p.referencia }}</a></td>
              <td>{{ p.nombre ?? '—' }}</td>
              <td>{{ p.categoriaNombre ?? '—' }}</td>
              <td class="numero">{{ p.precioVenta !== null ? (p.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '—' }}</td>
              <td class="numero">{{ p.stock }}</td>
              <td class="falta">{{ faltan(p) }}</td>
            </tr>
          } @empty {
            @if (!productos.isLoading()) { <tr><td colspan="7" class="vacio">No hay productos pendientes. ¡Todo está listo para vender!</td></tr> }
          }
        </tbody>
      </table>
    </div>
    <mat-paginator [length]="productos.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="50" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .resumen { color: var(--mat-sys-on-surface-variant); display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
    .chip { font: var(--mat-sys-label-medium); padding: 2px 10px; border-radius: 12px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); }
    .completar { margin-bottom: 16px; }
    .rejilla { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: 4px 12px; }
    .boton { display: flex; align-items: flex-start; padding-top: 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 4px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; }
    .falta { color: var(--mat-sys-error); font-size: 13px; }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 24px; }
  `,
})
export class Pendientes {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  protected readonly verCostos = inject(Sesion).tiene('productos.ver_costos');
  protected readonly error = mensajeError;
  protected readonly pagina = signal(0);
  protected readonly ocupado = signal(false);
  protected readonly seleccion = signal(new Set<string>());
  protected readonly marcados = computed(() => [...this.seleccion()]);

  protected readonly form = inject(FormBuilder).group({
    nombre: [''],
    categoriaId: [null as string | null],
    marcaId: [null as string | null],
    proveedorId: [null as string | null],
    precioVenta: [null as number | null, Validators.min(0)],
    costo: [null as number | null, Validators.min(0)],
  });
  private readonly cambios = signal(0);
  protected readonly algoLleno = computed(() => {
    this.cambios();
    const v = this.form.getRawValue();
    return !!(v.nombre?.trim() || v.categoriaId || v.marcaId || v.proveedorId || v.precioVenta !== null || v.costo !== null);
  });

  protected readonly resumen = rxResource({
    stream: () => this.http.get<ResumenPendientes>(api('/api/v1/productos/pendientes/resumen')),
  });
  protected readonly productos = rxResource({
    params: () => this.pagina(),
    stream: ({ params }) =>
      this.http.get<Pagina<Producto>>(api('/api/v1/productos'), {
        params: new HttpParams().set('estado', 'pendiente').set('pagina', params + 1).set('tamano', 50),
      }),
  });
  protected readonly categorias = rxResource({ stream: () => this.http.get<Categoria[]>(api('/api/v1/categorias')) });
  protected readonly marcas = rxResource({ stream: () => this.http.get<Marca[]>(api('/api/v1/marcas')) });
  protected readonly proveedores = rxResource({
    stream: () =>
      this.http
        .get<Pagina<Proveedor>>(api('/api/v1/proveedores'), { params: new HttpParams().set('activo', true).set('tamano', 100) })
        .pipe(map(p => p.items)),
  });

  protected readonly camposResumen = computed(() =>
    Object.entries(this.resumen.value()?.porCampo ?? {})
      .filter(([, cantidad]) => cantidad > 0)
      .map(([campo, cantidad]) => ({ campo, cantidad, texto: campoFaltante(campo) })),
  );
  protected readonly todosMarcados = computed(() => {
    const items = this.productos.value()?.items ?? [];
    return items.length > 0 && items.every(p => this.seleccion().has(p.id));
  });

  constructor() {
    this.form.valueChanges.subscribe(() => this.cambios.update(x => x + 1));
  }

  protected faltan(p: Producto): string {
    return p.camposFaltantes.map(campoFaltante).join(', ');
  }

  protected marcar(id: string, marcado: boolean): void {
    this.seleccion.update(s => {
      const nueva = new Set(s);
      if (marcado) nueva.add(id);
      else nueva.delete(id);
      return nueva;
    });
  }

  protected marcarTodos(marcado: boolean): void {
    const ids = (this.productos.value()?.items ?? []).map(p => p.id);
    this.seleccion.update(s => {
      const nueva = new Set(s);
      for (const id of ids) {
        if (marcado) nueva.add(id);
        else nueva.delete(id);
      }
      return nueva;
    });
  }

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected async completar(): Promise<void> {
    const v = this.form.getRawValue();
    this.ocupado.set(true);
    try {
      await firstValueFrom(
        this.http.patch(api('/api/v1/productos/lote'), {
          productoIds: this.marcados(),
          nombre: this.marcados().length === 1 ? v.nombre?.trim() || null : null,
          categoriaId: v.categoriaId,
          marcaId: v.marcaId,
          proveedorId: v.proveedorId,
          precioVenta: v.precioVenta,
          costo: this.verCostos ? v.costo : null,
        }),
      );
      this.avisos.ok('Productos actualizados. Los que quedaron completos ya se pueden vender.');
      this.seleccion.set(new Set());
      this.form.reset();
      this.productos.reload();
      this.resumen.reload();
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }
}
