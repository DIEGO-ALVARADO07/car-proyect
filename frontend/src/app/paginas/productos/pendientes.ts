import { CurrencyPipe, formatCurrency } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, Injector, LOCALE_ID, afterNextRender, computed, inject, signal } from '@angular/core';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, codigoError, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { OpcionesCatalogo, Pagina, ProductoDetalle, ResumenPendientes } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { campoFaltante } from '../../core/textos';

/**
 * RF-IMP-10 a 13: bandeja de productos pendientes. Se completan de dos formas: en la misma tabla, uno por uno, o con
 * el formulario de arriba, que aplica un dato a todos los marcados.
 *
 * Solo se edita una fila a la vez. Al pasar a otra se guarda la anterior, como en una hoja de cálculo; si no se puede
 * guardar, la fila sigue abierta con lo escrito.
 */
@Component({
  selector: 'app-pendientes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, MatButtonModule, MatCardModule, MatCheckboxModule, MatFormFieldModule, MatIconModule,
    MatInputModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTooltipModule,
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
        <p><strong>Varios a la vez:</strong> {{ marcados().length }} marcados. Lo que llene se aplica a todos; lo que deje vacío no cambia.</p>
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
              @for (c of opciones.value()?.categorias; track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Marca</mat-label>
            <mat-select formControlName="marcaId">
              <mat-option [value]="null">Sin cambiar</mat-option>
              @for (m of opciones.value()?.marcas; track m.id) { <mat-option [value]="m.id">{{ m.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Proveedor</mat-label>
            <mat-select formControlName="proveedorId">
              <mat-option [value]="null">Sin cambiar</mat-option>
              @for (p of opciones.value()?.proveedores; track p.id) { <mat-option [value]="p.id">{{ p.nombre }}</mat-option> }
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

    <p class="ayuda"><strong>Uno por uno:</strong> pulse un producto para completarlo en la tabla. <kbd>Enter</kbd> guarda y pasa al siguiente; <kbd>Esc</kbd> descarta.</p>
    @if (productos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (productos.error()) { <p class="negativo">{{ error(productos.error()) }}</p> }
    <div class="tabla-ancha">
      <table class="tabla">
        <thead>
          <tr>
            <th><mat-checkbox [checked]="todosMarcados()" [indeterminate]="marcados().length > 0 && !todosMarcados()" (change)="marcarTodos($event.checked)" aria-label="Marcar todos" /></th>
            <th>Referencia</th><th>Nombre</th><th>Categoría</th><th>Proveedor</th><th class="numero">Precio</th>
            @if (verCostos) { <th class="numero">Costo</th> }
            <th class="numero">Stock</th><th aria-label="Acciones"></th>
          </tr>
        </thead>
        <tbody>
          @for (p of productos.value()?.items ?? []; track p.id) {
            @if (editando() === p.id) {
              <tr class="editando" [formGroup]="fila" (keydown)="tecla($event)">
                <td></td>
                <td>{{ p.referencia }}</td>
                <td><input class="celda" formControlName="nombre" maxlength="200" aria-label="Nombre" data-campo="nombre" [class.falta]="falta(p, 'nombre')" /></td>
                <td>
                  <mat-select class="celda" formControlName="categoriaId" aria-label="Categoría" data-campo="categoria" placeholder="Elegir" [class.falta]="falta(p, 'categoria')">
                    @for (c of opciones.value()?.categorias; track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
                  </mat-select>
                </td>
                <td>
                  @if (falta(p, 'proveedor')) {
                    <mat-select class="celda falta" formControlName="proveedorId" aria-label="Proveedor" data-campo="proveedor" placeholder="Elegir">
                      @for (o of opciones.value()?.proveedores; track o.id) { <mat-option [value]="o.id">{{ o.nombre }}</mat-option> }
                    </mat-select>
                  } @else { {{ p.proveedorPrincipalNombre }} }
                </td>
                <td><input class="celda numero" type="number" min="0" formControlName="precioVenta" aria-label="Precio de venta" data-campo="precio_venta" [class.falta]="falta(p, 'precio_venta')" /></td>
                @if (verCostos) {
                  <td><input class="celda numero" type="number" min="0" formControlName="costo" aria-label="Costo" data-campo="costo" [class.falta]="falta(p, 'costo')" /></td>
                }
                <td class="numero">{{ p.stock }}</td>
                <td class="botones">
                  <button mat-icon-button type="button" (click)="guardarFila()" [disabled]="ocupado()" matTooltip="Guardar (Enter)" aria-label="Guardar"><mat-icon>check</mat-icon></button>
                  <button mat-icon-button type="button" (click)="descartar()" [disabled]="ocupado()" matTooltip="Descartar (Esc)" aria-label="Descartar"><mat-icon>close</mat-icon></button>
                </td>
              </tr>
            } @else {
              <tr class="fila" (click)="pulsar($event, p)">
                <td><mat-checkbox [checked]="seleccion().has(p.id)" (change)="marcar(p.id, $event.checked)" [aria-label]="'Marcar ' + p.referencia" /></td>
                <td><a [routerLink]="['/productos', p.id]">{{ p.referencia }}</a></td>
                <td data-campo="nombre">@if (falta(p, 'nombre')) { <span class="sin-dato">Falta</span> } @else { {{ p.nombre }} }</td>
                <td data-campo="categoria">@if (falta(p, 'categoria')) { <span class="sin-dato">Falta</span> } @else { {{ p.categoriaNombre }} }</td>
                <td data-campo="proveedor">@if (falta(p, 'proveedor')) { <span class="sin-dato">Falta</span> } @else { {{ p.proveedorPrincipalNombre }} }</td>
                <td class="numero" data-campo="precio_venta">@if (falta(p, 'precio_venta')) { <span class="sin-dato">Falta</span> } @else { {{ p.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} }</td>
                @if (verCostos) {
                  <td class="numero" data-campo="costo">@if (falta(p, 'costo')) { <span class="sin-dato">Falta</span> } @else { {{ p.costo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} }</td>
                }
                <td class="numero">{{ p.stock }}</td>
                <td class="botones">
                  @if (!verCostos && falta(p, 'costo')) { <span class="sin-dato">Falta el costo</span> }
                  <button mat-icon-button type="button" (click)="editar(p); $event.stopPropagation()" [disabled]="ocupado()" matTooltip="Completar" [attr.aria-label]="'Completar ' + p.referencia"><mat-icon>edit</mat-icon></button>
                </td>
              </tr>
            }
          } @empty {
            @if (!productos.isLoading() && !productos.error()) { <tr><td [attr.colspan]="verCostos ? 9 : 8" class="vacio">No hay productos pendientes. ¡Todo está listo para vender!</td></tr> }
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
    .ayuda { color: var(--mat-sys-on-surface-variant); }
    kbd { font: inherit; padding: 1px 6px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; }
    .fila, .editando { background: var(--mat-sys-surface); }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container); }
    .editando { background: var(--mat-sys-surface-container-high); }
    /* Si la tabla no cabe, siempre se ve de qué producto es la fila y cómo guardarla. */
    .botones { position: sticky; right: 0; z-index: 1; background: inherit; }
    @media (min-width: 600px) { .tabla tbody td:nth-child(2) { position: sticky; left: 0; z-index: 1; background: inherit; } }
    .sin-dato { color: var(--mat-sys-error); font-size: 13px; }
    .botones { white-space: nowrap; text-align: right; }
    .celda { box-sizing: border-box; width: 100%; min-width: 120px; height: 36px; padding: 0 8px; border: 1px solid var(--mat-sys-outline); border-radius: 4px; background: var(--mat-sys-surface); color: var(--mat-sys-on-surface); font: inherit; }
    mat-select.celda { display: flex; align-items: center; }
    .celda.numero { min-width: 88px; appearance: textfield; }
    .celda.numero::-webkit-inner-spin-button { appearance: none; }
    .celda.falta { border-color: var(--mat-sys-error); }
    .celda:focus { outline: 2px solid var(--mat-sys-primary); outline-offset: -1px; }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 24px; }
  `,
})
export class Pendientes {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  private readonly elemento = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);
  private readonly idioma = inject(LOCALE_ID);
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

  /** Id del producto que se está completando en la tabla, y lo que se escribe en su fila. */
  protected readonly editando = signal<string | null>(null);
  protected readonly fila = inject(FormBuilder).group({
    nombre: [''],
    categoriaId: [null as string | null],
    proveedorId: [null as string | null],
    precioVenta: [null as number | null],
    costo: [null as number | null],
  });

  private readonly cambios = signal(0);
  protected readonly algoLleno = computed(() => {
    this.cambios();
    const v = this.form.getRawValue();
    return !!(v.nombre?.trim() || v.categoriaId || v.marcaId || v.proveedorId || v.precioVenta !== null || v.costo !== null);
  });

  protected readonly resumen = consulta({
    stream: () => this.http.get<ResumenPendientes>(api('/api/v1/productos/pendientes/resumen')),
  });
  protected readonly productos = consulta({
    params: () => this.pagina(),
    stream: ({ params }) =>
      this.http.get<Pagina<ProductoDetalle>>(api('/api/v1/productos'), {
        params: new HttpParams().set('estado', 'pendiente').set('pagina', params + 1).set('tamano', 50),
      }),
  });
  protected readonly opciones = consulta({ stream: () => this.http.get<OpcionesCatalogo>(api('/api/v1/catalogo/opciones')) });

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

  protected falta(p: ProductoDetalle, campo: string): boolean {
    return p.camposFaltantes.includes(campo);
  }

  /** Pulsar en cualquier parte de la fila la abre, salvo en el enlace o en la casilla. */
  protected pulsar(e: MouseEvent, p: ProductoDetalle): void {
    const donde = e.target as HTMLElement;
    if (donde.closest('a, button, mat-checkbox')) return;
    void this.editar(p, donde.closest<HTMLElement>('[data-campo]')?.dataset['campo']);
  }

  protected async editar(p: ProductoDetalle, campo?: string): Promise<void> {
    if (!(await this.guardarFila())) return;
    this.fila.reset({ nombre: p.nombre ?? '', categoriaId: p.categoriaId, proveedorId: null, precioVenta: p.precioVenta, costo: p.costo });
    this.editando.set(p.id);
    // Se empieza en el dato que se pulsó o, si no, en el primero que falta.
    afterNextRender(
      () => {
        const celdas = [...this.elemento.nativeElement.querySelectorAll<HTMLElement>('.editando .celda')];
        (celdas.find(c => c.dataset['campo'] === campo) ?? celdas.find(c => c.classList.contains('falta')) ?? celdas[0])?.focus();
      },
      { injector: this.inyector },
    );
  }

  protected tecla(e: KeyboardEvent): void {
    // Enter y Esc también abren y cierran las listas: esos ya los atendió la lista.
    if (e.defaultPrevented || (e.target as HTMLElement).closest('button')) return;
    if (e.key === 'Escape') this.descartar();
    else if (e.key === 'Enter' && !(e.target as HTMLElement).closest('mat-select')) {
      e.preventDefault();
      void this.guardarYSeguir();
    }
  }

  protected descartar(): void {
    this.editando.set(null);
  }

  private async guardarYSeguir(): Promise<void> {
    const items = this.productos.value()?.items ?? [];
    const siguiente = items[items.findIndex(p => p.id === this.editando()) + 1];
    if ((await this.guardarFila()) && siguiente) await this.editar(siguiente);
  }

  /** Guarda la fila abierta y la cierra. Devuelve false si no se pudo: la fila sigue abierta con lo escrito. */
  protected async guardarFila(): Promise<boolean> {
    const p = this.productos.value()?.items.find(x => x.id === this.editando());
    if (!p) return true;
    if (this.ocupado()) return false;
    const v = this.fila.getRawValue();
    const nombre = v.nombre?.trim() || null;
    const cambios = {
      ...(nombre && nombre !== p.nombre ? { nombre } : {}),
      ...(v.categoriaId && v.categoriaId !== p.categoriaId ? { categoriaId: v.categoriaId } : {}),
      ...(v.proveedorId ? { proveedorId: v.proveedorId } : {}),
      ...(v.precioVenta !== null && v.precioVenta !== p.precioVenta ? { precioVenta: v.precioVenta } : {}),
      ...(this.verCostos && v.costo !== null && v.costo !== p.costo ? { costo: v.costo } : {}),
    };
    if (Object.keys(cambios).length === 0) {
      this.editando.set(null);
      return true;
    }
    this.ocupado.set(true);
    try {
      const [guardado] = await firstValueFrom(
        this.http.patch<ProductoDetalle[]>(api('/api/v1/productos/lote'), { productoIds: [p.id], version: p.version, ...cambios }),
      );
      this.editando.set(null);
      this.poner(guardado);
      if (guardado.estado !== 'pendiente') this.avisos.ok(`${guardado.referencia} quedó completo: ya se puede vender.`);
      return true;
    } catch (e) {
      if (codigoError(e) === 'producto.cambiado') await this.traerCambio(p);
      else this.avisos.error(e);
      return false;
    } finally {
      this.ocupado.set(false);
    }
  }

  /** Otra persona cambió el producto: la fila toma sus datos, conserva lo que se escribió aquí y se revisa antes de guardar. */
  private async traerCambio(p: ProductoDetalle): Promise<void> {
    try {
      const actual = await firstValueFrom(this.http.get<ProductoDetalle>(api(`/api/v1/productos/${p.id}`)));
      if (actual.estado !== 'pendiente') this.editando.set(null);
      const c = this.fila.controls;
      const pesos = (n: number | null) => formatCurrency(n ?? 0, this.idioma, '$', 'COP', '1.0-2');
      const choques: string[] = [];
      const actualizar = <T>(control: FormControl<T>, antes: T, ahora: T, texto: string): void => {
        if (ahora === antes || control.value === ahora) return;
        if (control.value === antes) control.setValue(ahora);
        else choques.push(texto);
      };
      actualizar(c.nombre, p.nombre ?? '', actual.nombre ?? '', `nombre "${actual.nombre}"`);
      actualizar(c.categoriaId, p.categoriaId, actual.categoriaId, `categoría ${actual.categoriaNombre}`);
      actualizar(c.precioVenta, p.precioVenta, actual.precioVenta, `precio ${pesos(actual.precioVenta)}`);
      actualizar(c.costo, p.costo, actual.costo, `costo ${pesos(actual.costo)}`);
      if (actual.proveedorPrincipalId) c.proveedorId.setValue(null);
      this.poner(actual);
      this.avisos.texto(
        actual.estado === 'pendiente'
          ? `${p.referencia} cambió mientras usted lo completaba. ${choques.length > 0 ? `Ahora tiene ${choques.join(' y ')}; si guarda, queda lo que usted escribió.` : 'Revise la fila y guarde de nuevo.'}`
          : `Otra persona ya completó ${p.referencia}. No se guardó lo que usted escribió.`,
      );
    } catch (e) {
      this.avisos.error(e);
    }
  }

  /** Muestra el producto como quedó; si ya no está pendiente, sale de la lista. No recarga la página: se perdería el sitio. */
  private poner(actual: ProductoDetalle): void {
    const pendiente = actual.estado === 'pendiente';
    this.productos.update(v => ({
      ...v,
      items: pendiente ? v.items.map(x => (x.id === actual.id ? actual : x)) : v.items.filter(x => x.id !== actual.id),
      total: pendiente ? v.total : v.total - 1,
    }));
    if (!pendiente) this.marcar(actual.id, false);
    this.resumen.reload();
    const v = this.productos.value();
    if (v && v.items.length === 0 && v.total > 0) {
      if (this.pagina() > 0) this.pagina.update(n => n - 1);
      else this.productos.reload();
    }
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

  protected async paginar(e: PageEvent): Promise<void> {
    if (await this.guardarFila()) this.pagina.set(e.pageIndex);
  }

  protected async completar(): Promise<void> {
    if (!(await this.guardarFila())) return;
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
