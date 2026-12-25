import { formatCurrency } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, LOCALE_ID, computed, effect, inject, input, signal } from '@angular/core';
import { AbstractControl, FormControl, FormGroup, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, of } from 'rxjs';
import { api, codigoError, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { Categoria, DefinicionAtributo, Marca, OpcionesCatalogo, ProductoDetalle } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { campoFaltante } from '../../core/textos';
import { DatosTexto, DialogoTexto } from '../ventas/dialogos-venta';

/** Un dato que cambió en el producto mientras esta persona lo editaba. */
interface CambioAjeno {
  etiqueta: string;
  antes: string;
  ahora: string;
  /** Esta persona también lo cambió: queda lo suyo, salvo que elija usar el nuevo. */
  choca: boolean;
  /** Pone en el formulario el dato nuevo. El estado no lo tiene: solo se informa. */
  usar?: () => void;
}

const ETIQUETAS = {
  referencia: 'Referencia',
  nombre: 'Nombre',
  descripcion: 'Descripción',
  categoriaId: 'Categoría',
  marcaId: 'Marca',
  unidadMedida: 'Unidad de medida',
  precioVenta: 'Precio de venta',
  costo: 'Costo',
  stockMinimo: 'Stock mínimo',
  stockMaximo: 'Stock máximo',
  ubicacion: 'Ubicación',
};
type Campo = keyof typeof ETIQUETAS;

/**
 * RF-CAT-01 a 05: crear o editar un producto. Si le faltan datos (nombre, precio, categoría…) queda
 * pendiente y no se puede vender. Los atributos extra salen de la plantilla de la industria de la empresa.
 *
 * D-39: si el producto cambió mientras se editaba, la API no guarda. El formulario conserva lo escrito,
 * trae los datos nuevos que esta persona no tocó y muestra qué cambió para revisarlo antes de guardar.
 */
@Component({
  selector: 'app-formulario-producto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, FormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatProgressBarModule, MatSelectModule, MatSlideToggleModule, MatTooltipModule,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button [routerLink]="id() ? ['/productos', id()] : ['/productos']" aria-label="Volver"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">{{ id() ? 'Editar producto' : 'Producto nuevo' }}</h1>
    </div>
    @if (producto.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (producto.error(); as e) { <p class="negativo">{{ textoError(e) }}</p> }

    <form [formGroup]="form" (ngSubmit)="guardar()" class="formulario">
      <mat-card appearance="outlined">
        <mat-card-content class="rejilla">
          <mat-form-field>
            <mat-label>Referencia</mat-label>
            <input matInput formControlName="referencia" required maxlength="60" />
          </mat-form-field>
          <mat-form-field class="doble">
            <mat-label>Nombre</mat-label>
            <input matInput formControlName="nombre" maxlength="200" />
          </mat-form-field>
          <mat-form-field class="completo">
            <mat-label>Descripción</mat-label>
            <textarea matInput formControlName="descripcion" rows="2" maxlength="1000"></textarea>
          </mat-form-field>
          <div class="con-boton">
            <mat-form-field>
              <mat-label>Categoría</mat-label>
              <mat-select formControlName="categoriaId">
                <mat-option [value]="null">Sin categoría</mat-option>
                @for (c of categoriasOrdenadas(); track c.id) {
                  <mat-option [value]="c.id">{{ c.nombre }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            @if (puedeGestionar) {
              <button mat-icon-button type="button" (click)="nuevaCategoria()" matTooltip="Categoría nueva" aria-label="Categoría nueva"><mat-icon>add</mat-icon></button>
            }
          </div>
          <div class="con-boton">
            <mat-form-field>
              <mat-label>Marca</mat-label>
              <mat-select formControlName="marcaId">
                <mat-option [value]="null">Sin marca</mat-option>
                @for (m of opciones.value()?.marcas; track m.id) {
                  <mat-option [value]="m.id">{{ m.nombre }}</mat-option>
                }
              </mat-select>
            </mat-form-field>
            @if (puedeGestionar) {
              <button mat-icon-button type="button" (click)="nuevaMarca()" matTooltip="Marca nueva" aria-label="Marca nueva"><mat-icon>add</mat-icon></button>
            }
          </div>
          <mat-form-field>
            <mat-label>Unidad de medida</mat-label>
            <input matInput formControlName="unidadMedida" placeholder="UND" maxlength="20" />
          </mat-form-field>
        </mat-card-content>
      </mat-card>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>Precio y stock</mat-card-title></mat-card-header>
        <mat-card-content class="rejilla">
          <mat-form-field>
            <mat-label>Precio de venta</mat-label>
            <input matInput type="number" min="0" formControlName="precioVenta" />
          </mat-form-field>
          @if (verCostos) {
            <mat-form-field>
              <mat-label>Costo</mat-label>
              <input matInput type="number" min="0" formControlName="costo" />
              @if (margen() !== null) { <mat-hint>Margen {{ margen() }}%</mat-hint> }
            </mat-form-field>
          }
          <mat-form-field>
            <mat-label>Stock mínimo</mat-label>
            <input matInput type="number" min="0" formControlName="stockMinimo" />
            <mat-hint>Por debajo aparece en faltantes</mat-hint>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Stock máximo (opcional)</mat-label>
            <input matInput type="number" min="0" formControlName="stockMaximo" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>Ubicación</mat-label>
            <input matInput formControlName="ubicacion" placeholder="Ej.: estante A-3" maxlength="60" />
          </mat-form-field>
        </mat-card-content>
      </mat-card>

      @if (atributos().length > 0) {
        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>Datos de {{ opciones.value()?.plantilla?.nombre?.toLowerCase() }}</mat-card-title></mat-card-header>
          <mat-card-content class="rejilla" [formGroup]="form.controls.atributos">
            @for (a of atributos(); track a.clave) {
              @switch (a.tipo) {
                @case ('opcion') {
                  <mat-form-field>
                    <mat-label>{{ a.etiqueta }}</mat-label>
                    <mat-select [formControlName]="a.clave">
                      <mat-option [value]="null">—</mat-option>
                      @for (o of a.opciones ?? []; track o) { <mat-option [value]="o">{{ o }}</mat-option> }
                    </mat-select>
                  </mat-form-field>
                }
                @case ('si_no') {
                  <mat-slide-toggle [formControlName]="a.clave" class="interruptor">{{ a.etiqueta }}</mat-slide-toggle>
                }
                @default {
                  <mat-form-field>
                    <mat-label>{{ a.etiqueta }}</mat-label>
                    <input matInput [type]="a.tipo === 'numero' ? 'number' : 'text'" [formControlName]="a.clave" />
                    @if (a.tipo === 'lista') { <mat-hint>Separados por coma</mat-hint> }
                  </mat-form-field>
                }
              }
            }
          </mat-card-content>
        </mat-card>
      }

      @if (cambios().length > 0) {
        <section class="cambios" role="alert">
          <h2>Este producto cambió mientras usted lo editaba</h2>
          <p>Todavía no se ha guardado nada. Revise y pulse Guardar de nuevo.</p>
          <ul>
            @for (c of cambios(); track c.etiqueta) {
              <li>
                <span><strong>{{ c.etiqueta }}:</strong> {{ c.antes }} → {{ c.ahora }}.</span>
                @if (c.choca) {
                  <span>Usted también lo cambió: se guardará lo que está en el formulario.</span>
                  <button mat-stroked-button type="button" (click)="usarNuevo(c)">Usar {{ c.ahora }}</button>
                } @else if (c.usar) {
                  <span>El formulario ya tiene el dato nuevo.</span>
                }
              </li>
            }
          </ul>
        </section>
      }
      @if (error()) { <p class="negativo">{{ error() }}</p> }
      <div class="acciones">
        <a mat-button [routerLink]="id() ? ['/productos', id()] : ['/productos']">Cancelar</a>
        <button mat-flat-button type="submit" [disabled]="form.invalid || guardando() || (id() && !base())">Guardar</button>
      </div>
    </form>
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .formulario { display: flex; flex-direction: column; gap: 16px; margin-top: 16px; max-width: 960px; }
    .rejilla { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 8px 16px; padding-top: 8px; }
    .doble { grid-column: span 2; }
    .completo { grid-column: 1 / -1; }
    @media (max-width: 600px) { .doble { grid-column: auto; } }
    .con-boton { display: flex; align-items: center; gap: 4px; }
    .con-boton mat-form-field { flex: 1; min-width: 0; }
    .interruptor { align-self: center; }
    mat-card-header { margin-bottom: 8px; }
    .cambios { padding: 12px 16px; border-radius: 12px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-surface); }
    .cambios h2 { font: var(--mat-sys-title-medium); margin: 0; }
    .cambios p { margin: 4px 0 8px; }
    .cambios ul { margin: 0; padding-left: 20px; }
    .cambios li { margin: 6px 0; overflow-wrap: anywhere; }
    .cambios li > * { margin-right: 6px; }
    .acciones { display: flex; justify-content: flex-end; gap: 8px; }
  `,
})
export class FormularioProducto {
  /** Vacío al crear; el id del producto al editar (ruta /productos/:id/editar). */
  readonly id = input<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  private readonly sesion = inject(Sesion);
  private readonly idioma = inject(LOCALE_ID);
  protected readonly verCostos = this.sesion.tiene('productos.ver_costos');
  protected readonly puedeGestionar = this.sesion.tiene('productos.gestionar');
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly textoError = mensajeError;
  /** El producto como estaba al abrirlo (o la última vez que se trajeron cambios ajenos). */
  protected readonly base = signal<ProductoDetalle | undefined>(undefined);
  protected readonly cambios = signal<CambioAjeno[]>([]);

  protected readonly form = new FormGroup({
    referencia: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    nombre: new FormControl('', { nonNullable: true }),
    descripcion: new FormControl('', { nonNullable: true }),
    categoriaId: new FormControl<string | null>(null),
    marcaId: new FormControl<string | null>(null),
    unidadMedida: new FormControl('UND', { nonNullable: true }),
    precioVenta: new FormControl<number | null>(null, Validators.min(0)),
    costo: new FormControl<number | null>(null, Validators.min(0)),
    stockMinimo: new FormControl<number | null>(0, Validators.min(0)),
    stockMaximo: new FormControl<number | null>(null, Validators.min(0)),
    ubicacion: new FormControl('', { nonNullable: true }),
    atributos: new FormGroup<Record<string, FormControl<unknown>>>({}),
  });

  private readonly precios = signal<{ precio: number | null; costo: number | null }>({ precio: null, costo: null });
  protected readonly margen = computed(() => {
    const { precio, costo } = this.precios();
    return precio && costo ? Math.round(((precio - costo) / precio) * 1000) / 10 : null;
  });

  protected readonly opciones = consulta({ stream: () => this.http.get<OpcionesCatalogo>(api('/api/v1/catalogo/opciones')) });
  protected readonly producto = consulta({
    params: () => this.id(),
    stream: ({ params }) => (params ? this.http.get<ProductoDetalle>(api(`/api/v1/productos/${params}`)) : of(undefined)),
  });

  protected readonly atributos = computed<DefinicionAtributo[]>(() => this.opciones.value()?.plantilla.atributos ?? []);

  /** Subcategorías debajo de su categoría, con sangría. */
  protected readonly categoriasOrdenadas = computed(() => {
    const todas = (this.opciones.value()?.categorias ?? []).filter(c => c.activa);
    const raiz = todas.filter(c => !c.categoriaPadreId);
    return raiz.flatMap(r => [
      r,
      ...todas.filter(c => c.categoriaPadreId === r.id).map(c => ({ ...c, nombre: `  — ${c.nombre}` })),
    ]);
  });

  constructor() {
    this.form.valueChanges.subscribe(v => this.precios.set({ precio: v.precioVenta ?? null, costo: v.costo ?? null }));
    effect(() => {
      const grupo = this.form.controls.atributos;
      for (const a of this.atributos()) {
        if (!grupo.contains(a.clave)) grupo.addControl(a.clave, new FormControl<unknown>(a.tipo === 'si_no' ? false : null));
      }
      const p = this.producto.value();
      if (p) this.cargar(p);
    });
  }

  private cargar(p: ProductoDetalle): void {
    this.base.set(p);
    this.form.patchValue(this.valores(p));
  }

  /** El producto con la forma del formulario. */
  private valores(p: ProductoDetalle) {
    const atributos: Record<string, unknown> = {};
    for (const a of this.atributos()) {
      const valor = p.atributos?.[a.clave];
      atributos[a.clave] = a.tipo === 'lista' && Array.isArray(valor) ? valor.join(', ') : (valor ?? (a.tipo === 'si_no' ? false : null));
    }
    return {
      referencia: p.referencia,
      nombre: p.nombre ?? '',
      descripcion: p.descripcion ?? '',
      categoriaId: p.categoriaId,
      marcaId: p.marcaId,
      unidadMedida: p.unidadMedida,
      precioVenta: p.precioVenta,
      costo: p.costo,
      stockMinimo: p.stockMinimo,
      stockMaximo: p.stockMaximo,
      ubicacion: p.ubicacion ?? '',
      atributos,
    };
  }

  private valorAtributo(a: DefinicionAtributo, v: unknown): unknown {
    if (v === null || v === undefined || v === '') return null;
    if (a.tipo === 'numero') return Number(v);
    if (a.tipo === 'lista') return String(v).split(',').map(x => x.trim()).filter(Boolean);
    return v;
  }

  /** Lo que se envía a la API. */
  private cuerpo() {
    const v = this.form.getRawValue();
    const atributos: Record<string, unknown> = {};
    for (const a of this.atributos()) {
      const valor = this.valorAtributo(a, v.atributos[a.clave]);
      if (valor !== null) atributos[a.clave] = valor;
    }
    const vacio = (t: string) => t.trim() || null;
    return {
      referencia: v.referencia.trim(),
      nombre: vacio(v.nombre),
      descripcion: vacio(v.descripcion),
      categoriaId: v.categoriaId,
      marcaId: v.marcaId,
      unidadMedida: vacio(v.unidadMedida),
      precioVenta: v.precioVenta,
      costo: this.verCostos ? v.costo : null,
      stockMinimo: v.stockMinimo ?? 0,
      stockMaximo: v.stockMaximo,
      ubicacion: vacio(v.ubicacion),
      atributos,
    };
  }

  /** Guarda. Si el producto cambió mientras se editaba, no guarda y deja los cambios a la vista. */
  private async enviar(): Promise<ProductoDetalle | undefined> {
    const id = this.id();
    if (!id) return firstValueFrom(this.http.post<ProductoDetalle>(api('/api/v1/productos'), this.cuerpo()));
    for (let intento = 1; ; intento++) {
      try {
        const cuerpo = { ...this.cuerpo(), version: this.base()?.version };
        return await firstValueFrom(this.http.put<ProductoDetalle>(api(`/api/v1/productos/${id}`), cuerpo));
      } catch (e) {
        if (codigoError(e) !== 'producto.cambiado' || intento === 3) throw e;
        // Si cambió algo que no está en este formulario (un vehículo, un proveedor), no hay qué revisar: se guarda.
        if (await this.traerCambios(id)) return undefined;
      }
    }
  }

  /**
   * Trae el producto actual y lo compara con el que se abrió. Lo que esta persona no tocó toma el dato
   * nuevo; lo que también cambió queda como lo escribió. Devuelve true si hay algo que revisar.
   */
  private async traerCambios(id: string): Promise<boolean> {
    const base = this.base()!;
    const actual = await firstValueFrom(this.http.get<ProductoDetalle>(api(`/api/v1/productos/${id}`)));
    const antes = this.valores(base);
    const ahora = this.valores(actual);
    const limpio = (v: unknown) => (v === null || v === undefined ? '' : String(v).trim());

    // Una categoría o marca recién creada por la otra persona todavía no está en las listas.
    this.opciones.update(o => ({
      ...o,
      categorias: !actual.categoriaId || o.categorias.some(c => c.id === actual.categoriaId)
        ? o.categorias
        : [...o.categorias, { id: actual.categoriaId, nombre: actual.categoriaNombre ?? '', categoriaPadreId: null, activa: true }],
      marcas: !actual.marcaId || o.marcas.some(m => m.id === actual.marcaId)
        ? o.marcas
        : [...o.marcas, { id: actual.marcaId, nombre: actual.marcaNombre ?? '' }],
    }));

    const cambios: CambioAjeno[] = [];
    const comparar = (etiqueta: string, control: AbstractControl, v0: unknown, v1: unknown, texto: (v: unknown, p: ProductoDetalle) => string) => {
      if (limpio(v0) === limpio(v1) || limpio(control.value) === limpio(v1)) return;
      const choca = limpio(control.value) !== limpio(v0);
      const usar = () => control.setValue(v1);
      if (!choca) usar();
      cambios.push({ etiqueta, antes: texto(v0, base), ahora: texto(v1, actual), choca, usar });
    };
    for (const campo of Object.keys(ETIQUETAS) as Campo[])
      comparar(ETIQUETAS[campo], this.form.controls[campo], antes[campo], ahora[campo], (v, p) => this.texto(campo, v, p));
    for (const a of this.atributos())
      comparar(a.etiqueta, this.form.controls.atributos.controls[a.clave], antes.atributos[a.clave], ahora.atributos[a.clave], (v, p) => this.texto(null, v, p));

    // El estado no se edita aquí, pero hay que saberlo: un producto inactivo no se vende.
    if ((base.estado === 'inactivo') !== (actual.estado === 'inactivo'))
      cambios.push({ etiqueta: 'Estado', antes: base.estado, ahora: actual.estado, choca: false });

    this.base.set(actual);
    this.cambios.set(cambios);
    return cambios.length > 0;
  }

  private texto(campo: Campo | null, v: unknown, p: ProductoDetalle): string {
    if (campo === 'categoriaId') return p.categoriaNombre ?? 'sin categoría';
    if (campo === 'marcaId') return p.marcaNombre ?? 'sin marca';
    if (v === null || v === undefined || v === '') return 'vacío';
    if (campo === 'precioVenta' || campo === 'costo') return formatCurrency(Number(v), this.idioma, '$', 'COP', '1.0-2');
    if (typeof v === 'boolean') return v ? 'sí' : 'no';
    return String(v);
  }

  protected usarNuevo(cambio: CambioAjeno): void {
    cambio.usar?.();
    this.cambios.update(lista => lista.map(c => (c === cambio ? { ...c, choca: false } : c)));
  }

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    try {
      const p = await this.enviar();
      if (!p) return;
      this.avisos.ok(p.estado === 'pendiente' ? `Guardado. Queda pendiente: falta ${p.camposFaltantes.map(campoFaltante).join(', ')}.` : 'Producto guardado.');
      await this.router.navigate(['/productos', p.id]);
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }

  private pedirNombre(titulo: string): Promise<string | undefined> {
    return firstValueFrom(
      this.dialogo
        .open<DialogoTexto, DatosTexto, string>(DialogoTexto, { data: { titulo, mensaje: '', etiqueta: 'Nombre', boton: 'Crear' } })
        .afterClosed(),
    );
  }

  protected async nuevaCategoria(): Promise<void> {
    const nombre = await this.pedirNombre('Categoría nueva');
    if (!nombre) return;
    try {
      const c = await firstValueFrom(this.http.post<Categoria>(api('/api/v1/categorias'), { nombre }));
      // Se agrega aquí: volver a pedir las listas recargaría el formulario y borraría lo escrito.
      this.opciones.update(o => ({ ...o, categorias: [...o.categorias, c] }));
      this.form.controls.categoriaId.setValue(c.id);
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async nuevaMarca(): Promise<void> {
    const nombre = await this.pedirNombre('Marca nueva');
    if (!nombre) return;
    try {
      const m = await firstValueFrom(this.http.post<Marca>(api('/api/v1/marcas'), { nombre }));
      this.opciones.update(o => ({ ...o, marcas: [...o.marcas, m] }));
      this.form.controls.marcaId.setValue(m.id);
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
