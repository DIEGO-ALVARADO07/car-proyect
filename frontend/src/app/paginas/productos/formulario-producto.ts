import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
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
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Categoria, DefinicionAtributo, Marca, PlantillaCatalogo, ProductoDetalle } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { campoFaltante } from '../../core/textos';
import { DatosTexto, DialogoTexto } from '../ventas/dialogos-venta';

/**
 * RF-CAT-01 a 05: crear o editar un producto. Si le faltan datos (nombre, precio, categoría…) queda
 * pendiente y no se puede vender. Los atributos extra salen de la plantilla de la industria de la empresa.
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
                @for (m of marcas.value() ?? []; track m.id) {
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
          <mat-card-header><mat-card-title>Datos de {{ plantilla.value()?.nombre?.toLowerCase() }}</mat-card-title></mat-card-header>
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

      @if (error()) { <p class="negativo">{{ error() }}</p> }
      <div class="acciones">
        <a mat-button [routerLink]="id() ? ['/productos', id()] : ['/productos']">Cancelar</a>
        <button mat-flat-button type="submit" [disabled]="form.invalid || guardando()">Guardar</button>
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
  protected readonly verCostos = this.sesion.tiene('productos.ver_costos');
  protected readonly puedeGestionar = this.sesion.tiene('productos.gestionar');
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);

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

  protected readonly categorias = rxResource({
    stream: () => this.http.get<Categoria[]>(api('/api/v1/categorias')),
  });
  protected readonly marcas = rxResource({
    stream: () => this.http.get<Marca[]>(api('/api/v1/marcas')),
  });
  protected readonly plantilla = rxResource({
    stream: () => this.http.get<PlantillaCatalogo>(api('/api/v1/catalogo/plantilla')),
  });
  protected readonly producto = rxResource({
    params: () => this.id(),
    stream: ({ params }) => (params ? this.http.get<ProductoDetalle>(api(`/api/v1/productos/${params}`)) : of(undefined)),
  });

  protected readonly atributos = computed<DefinicionAtributo[]>(() => this.plantilla.value()?.atributos ?? []);

  /** Subcategorías debajo de su categoría, con sangría. */
  protected readonly categoriasOrdenadas = computed(() => {
    const todas = (this.categorias.value() ?? []).filter(c => c.activa);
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
    const atributos: Record<string, unknown> = {};
    for (const a of this.atributos()) {
      const valor = p.atributos?.[a.clave];
      atributos[a.clave] = a.tipo === 'lista' && Array.isArray(valor) ? valor.join(', ') : (valor ?? (a.tipo === 'si_no' ? false : null));
    }
    this.form.patchValue({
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
    });
  }

  private valorAtributo(a: DefinicionAtributo, v: unknown): unknown {
    if (v === null || v === undefined || v === '') return null;
    if (a.tipo === 'numero') return Number(v);
    if (a.tipo === 'lista') return String(v).split(',').map(x => x.trim()).filter(Boolean);
    return v;
  }

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const atributos: Record<string, unknown> = {};
    for (const a of this.atributos()) {
      const valor = this.valorAtributo(a, v.atributos[a.clave]);
      if (valor !== null) atributos[a.clave] = valor;
    }
    const vacio = (t: string) => t.trim() || null;
    const cuerpo = {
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
    try {
      const id = this.id();
      const p = id
        ? await firstValueFrom(this.http.put<ProductoDetalle>(api(`/api/v1/productos/${id}`), cuerpo))
        : await firstValueFrom(this.http.post<ProductoDetalle>(api('/api/v1/productos'), cuerpo));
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
      this.categorias.reload();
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
      this.marcas.reload();
      this.form.controls.marcaId.setValue(m.id);
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
