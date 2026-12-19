import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { fechaIso } from '../../core/fechas';
import { Producto, Recepcion } from '../../core/modelos';
import { ESTADOS_RECEPCION } from '../../core/textos';
import { BuscadorProducto } from '../../compartido/buscador-producto';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';

interface LineaEditable {
  productoId: string | null;
  referencia: string | null;
  nombre: string | null;
  descripcionFactura: string | null;
  referenciaProveedor: string | null;
  incluida: boolean;
  cantidad: number;
  costoUnitario: number;
  precioVentaNuevo: number | null;
  precioVentaAnterior: number | null;
  costoPromedioActual: number | null;
}

/**
 * RF-COM-06, 10, RN-27 a 30: revisar lo que llegó antes de guardar. Mientras está en revisión no cambia
 * nada; al confirmar suma el stock, recalcula el costo promedio, aplica los precios nuevos y agenda el pago.
 */
@Component({
  selector: 'app-recepcion',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatCardModule, MatCheckboxModule, MatDatepickerModule,
    MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule, MatTooltipModule, BuscadorProducto,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/compras/recepciones" aria-label="Volver a las recepciones"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Recepción de {{ recepcion.value()?.proveedorNombre }}</h1>
    </div>
    @if (recepcion.isLoading() && !recepcion.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (recepcion.error()) { <p class="negativo">{{ error(recepcion.error()) }}</p> }

    @if (recepcion.value(); as r) {
      <p class="resumen">
        <strong>{{ estados[r.estado] }}</strong> · llegó {{ r.fecha | date: 'mediumDate' }} · recibió {{ r.recibidoPorNombre }}
        @if (r.ordenNumero) { · orden <a [routerLink]="['/compras/ordenes', r.ordenCompraId]">{{ r.ordenNumero }}</a> }
        @if (r.fechaVencimientoPago) { · se paga el {{ r.fechaVencimientoPago | date: 'mediumDate' }} }
        @if (r.archivoNombre) { · <a href="" (click)="$event.preventDefault(); pdf(r)">ver el PDF</a> }
      </p>
      @if (editable()) {
        <p class="aviso">En revisión: todavía no cambia el stock ni los precios. Revise cantidades, costos y precios de venta, y pulse <strong>Confirmar</strong>.</p>
      }
      @for (a of r.advertenciasLectura; track $index) { <p class="advertencia"><mat-icon>warning</mat-icon> {{ a }}</p> }

      <mat-card appearance="outlined">
        <mat-card-content class="rejilla">
          <mat-form-field>
            <mat-label>N.º de factura del proveedor</mat-label>
            <input matInput [formControl]="numeroFactura" [readonly]="!editable()" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>Fecha de la factura</mat-label>
            <input matInput [matDatepicker]="selector" [formControl]="fechaFactura" [readonly]="!editable()" />
            <mat-datepicker-toggle matIconSuffix [for]="selector" [disabled]="!editable()" />
            <mat-datepicker #selector />
          </mat-form-field>
          <mat-form-field>
            <mat-label>Total de la factura (con impuestos)</mat-label>
            <input matInput type="number" min="0" [formControl]="totalFactura" [readonly]="!editable()" />
            <mat-hint>Es el valor que se agenda para pagar</mat-hint>
          </mat-form-field>
          <mat-form-field>
            <mat-label>Notas</mat-label>
            <input matInput [formControl]="notas" [readonly]="!editable()" />
          </mat-form-field>
        </mat-card-content>
      </mat-card>

      <h2 class="subtitulo">Productos</h2>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead>
            <tr>
              @if (editable()) { <th></th> }
              <th>Producto</th><th class="numero">Cant.</th><th class="numero">Costo</th><th class="numero" title="Costo promedio actual">Prom. hoy</th>
              <th class="numero">Precio venta</th><th class="numero">Margen</th><th class="numero">Subtotal</th>
            </tr>
          </thead>
          <tbody>
            @for (l of lineas(); track $index; let i = $index) {
              <tr [class.excluida]="!l.incluida">
                @if (editable()) {
                  <td><mat-checkbox [checked]="l.incluida" (change)="cambiar(i, { incluida: $event.checked })" matTooltip="Desmarque lo que no llegó" aria-label="Llegó" /></td>
                }
                <td class="producto">
                  @if (l.productoId) {
                    <strong>{{ l.referencia }}</strong> {{ l.nombre }}
                  } @else {
                    <span class="negativo">Sin producto:</span>
                  }
                  @if (l.descripcionFactura) { <br /><small>Factura: {{ l.descripcionFactura }} @if (l.referenciaProveedor) { ({{ l.referenciaProveedor }}) }</small> }
                  @if (!l.productoId && editable()) {
                    <app-buscador-producto etiqueta="¿Qué producto es?" (elegido)="asignar(i, $event)" />
                  }
                </td>
                <td class="numero">
                  @if (editable()) { <input class="celda" type="number" min="0" [value]="l.cantidad" (change)="numero(i, 'cantidad', $event)" aria-label="Cantidad" /> } @else { {{ l.cantidad }} }
                </td>
                <td class="numero">
                  @if (editable()) { <input class="celda" type="number" min="0" [value]="l.costoUnitario" (change)="numero(i, 'costoUnitario', $event)" aria-label="Costo unitario" /> }
                  @else { {{ l.costoUnitario | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} }
                </td>
                <td class="numero" [class.sube]="l.costoPromedioActual !== null && l.costoUnitario > l.costoPromedioActual">
                  {{ l.costoPromedioActual !== null ? (l.costoPromedioActual | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '—' }}
                </td>
                <td class="numero">
                  @if (editable()) {
                    <input class="celda" type="number" min="0" [value]="l.precioVentaNuevo ?? l.precioVentaAnterior ?? ''" (change)="precio(i, $event)" aria-label="Precio de venta" />
                    @if (l.precioVentaNuevo !== null && l.precioVentaNuevo !== l.precioVentaAnterior) {
                      <br /><small>antes {{ l.precioVentaAnterior !== null ? (l.precioVentaAnterior | currency: 'COP' : 'symbol-narrow' : '1.0-0') : 'sin precio' }}</small>
                    }
                  } @else {
                    {{ (l.precioVentaNuevo ?? l.precioVentaAnterior) !== null ? ((l.precioVentaNuevo ?? l.precioVentaAnterior) | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '—' }}
                  }
                </td>
                <td class="numero" [class.negativo]="(margen(l) ?? 100) < 10">{{ margen(l) !== null ? margen(l) + '%' : '' }}</td>
                <td class="numero">{{ l.incluida ? (l.cantidad * l.costoUnitario | currency: 'COP' : 'symbol-narrow' : '1.0-0') : 'No llegó' }}</td>
              </tr>
            }
          </tbody>
          <tfoot>
            <tr><td [attr.colspan]="editable() ? 7 : 6" class="numero">Total</td><td class="numero"><strong>{{ total() | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong></td></tr>
          </tfoot>
        </table>
      </div>
      @if (editable()) {
        <div class="agregar"><app-buscador-producto etiqueta="Agregar un producto que llegó" (elegido)="agregar($event)" /></div>
        <div class="acciones">
          <button mat-button class="peligro" (click)="descartar(r)" [disabled]="ocupado()">Descartar</button>
          <span class="crece"></span>
          <button mat-stroked-button (click)="guardar(r)" [disabled]="ocupado()"><mat-icon>save</mat-icon> Guardar borrador</button>
          <button mat-flat-button (click)="confirmar(r)" [disabled]="ocupado() || sinProducto()"
            [matTooltip]="sinProducto() ? 'Hay líneas sin producto: asígnelo o desmárquelas' : ''">
            <mat-icon>check</mat-icon> Confirmar recepción
          </button>
        </div>
      }
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .resumen { color: var(--mat-sys-on-surface-variant); }
    .aviso { padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); }
    .advertencia { display: flex; align-items: center; gap: 8px; color: #8a5a00; margin: 4px 0; }
    .rejilla { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 8px 16px; padding-top: 8px; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 6px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; vertical-align: top; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .producto { min-width: 180px; }
    .excluida td { opacity: 0.5; }
    .sube { color: #b26a00; }
    .celda { width: 84px; text-align: right; padding: 6px; font: inherit; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; background: transparent; color: inherit; }
    .agregar { max-width: 480px; margin-top: 16px; }
    .acciones { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; margin-top: 8px; }
    .crece { flex: 1; }
    .peligro { color: var(--mat-sys-error); }
    small { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class RecepcionRevision {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_RECEPCION;
  protected readonly ocupado = signal(false);
  protected readonly lineas = signal<LineaEditable[]>([]);
  protected readonly numeroFactura = new FormControl('', { nonNullable: true });
  protected readonly fechaFactura = new FormControl<Date | null>(null);
  protected readonly totalFactura = new FormControl<number | null>(null);
  protected readonly notas = new FormControl('', { nonNullable: true });

  protected readonly recepcion = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Recepcion>(api(`/api/v1/compras/recepciones/${params}`)),
  });

  protected readonly editable = computed(() => this.recepcion.value()?.estado === 'en_revision');
  protected readonly total = computed(() => this.lineas().filter(l => l.incluida).reduce((s, l) => s + l.cantidad * l.costoUnitario, 0));
  protected readonly sinProducto = computed(() => this.lineas().some(l => l.incluida && !l.productoId));

  constructor() {
    effect(() => {
      const r = this.recepcion.value();
      if (!r) return;
      this.lineas.set(
        r.lineas.map(l => ({
          productoId: l.productoId,
          referencia: l.referencia,
          nombre: l.nombre,
          descripcionFactura: l.descripcionFactura,
          referenciaProveedor: l.referenciaProveedor,
          incluida: l.incluida,
          cantidad: l.cantidad,
          costoUnitario: l.costoUnitario,
          precioVentaNuevo: l.precioVentaNuevo,
          precioVentaAnterior: l.precioVentaAnterior,
          costoPromedioActual: l.costoPromedioActual,
        })),
      );
      this.numeroFactura.setValue(r.numeroFacturaProveedor ?? '');
      this.fechaFactura.setValue(r.fechaFactura ? new Date(`${r.fechaFactura}T00:00:00`) : null);
      this.totalFactura.setValue(r.totalFactura);
      this.notas.setValue(r.notas ?? '');
    });
  }

  protected margen(l: LineaEditable): number | null {
    const precio = l.precioVentaNuevo ?? l.precioVentaAnterior;
    return precio && l.costoUnitario ? Math.round(((precio - l.costoUnitario) / precio) * 100) : null;
  }

  protected cambiar(i: number, cambio: Partial<LineaEditable>): void {
    this.lineas.update(ls => ls.map((l, j) => (j === i ? { ...l, ...cambio } : l)));
  }

  protected numero(i: number, campo: 'cantidad' | 'costoUnitario', e: Event): void {
    this.cambiar(i, { [campo]: Math.max(0, Number((e.target as HTMLInputElement).value) || 0) });
  }

  protected precio(i: number, e: Event): void {
    const texto = (e.target as HTMLInputElement).value;
    this.cambiar(i, { precioVentaNuevo: texto === '' ? null : Math.max(0, Number(texto)) });
  }

  protected asignar(i: number, p: Producto): void {
    this.cambiar(i, { productoId: p.id, referencia: p.referencia, nombre: p.nombre, precioVentaAnterior: p.precioVenta, costoPromedioActual: p.costo });
  }

  protected agregar(p: Producto): void {
    this.lineas.update(ls => [
      ...ls,
      {
        productoId: p.id, referencia: p.referencia, nombre: p.nombre, descripcionFactura: null, referenciaProveedor: null, incluida: true,
        cantidad: 1, costoUnitario: p.costo ?? 0, precioVentaNuevo: null, precioVentaAnterior: p.precioVenta, costoPromedioActual: p.costo,
      },
    ]);
  }

  private cuerpo() {
    return {
      numeroFacturaProveedor: this.numeroFactura.value.trim() || null,
      fechaFactura: this.fechaFactura.value ? fechaIso(new Date(this.fechaFactura.value)) : null,
      totalFactura: this.totalFactura.value,
      notas: this.notas.value.trim() || null,
      lineas: this.lineas().map(l => ({
        productoId: l.productoId,
        cantidad: l.cantidad,
        costoUnitario: l.costoUnitario,
        precioVentaNuevo: l.precioVentaNuevo !== null && l.precioVentaNuevo !== l.precioVentaAnterior ? l.precioVentaNuevo : null,
        referenciaProveedor: l.referenciaProveedor,
        incluida: l.incluida,
        descripcionFactura: l.descripcionFactura,
      })),
    };
  }

  protected async guardar(r: Recepcion): Promise<boolean> {
    this.ocupado.set(true);
    try {
      this.recepcion.set(await firstValueFrom(this.http.put<Recepcion>(api(`/api/v1/compras/recepciones/${r.id}`), this.cuerpo())));
      this.avisos.ok('Borrador guardado.');
      return true;
    } catch (e) {
      this.avisos.error(e);
      return false;
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async confirmar(r: Recepcion): Promise<void> {
    if (!(await this.guardar(r))) return;
    this.ocupado.set(true);
    try {
      const confirmada = await firstValueFrom(this.http.post<Recepcion>(api(`/api/v1/compras/recepciones/${r.id}/confirmar`), {}));
      this.recepcion.set(confirmada);
      this.avisos.ok(
        `Recepción confirmada: stock y precios actualizados.${confirmada.fechaVencimientoPago ? ' Pago agendado para el ' + new Date(`${confirmada.fechaVencimientoPago}T00:00:00`).toLocaleDateString('es-CO') + '.' : ''}`,
      );
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async descartar(r: Recepcion): Promise<void> {
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: { titulo: 'Descartar la recepción', mensaje: 'No queda ningún efecto: ni stock, ni precios, ni pago. No se puede deshacer.', boton: 'Descartar', peligro: true },
        })
        .afterClosed(),
    );
    if (!si) return;
    try {
      await firstValueFrom(this.http.post(api(`/api/v1/compras/recepciones/${r.id}/descartar`), {}));
      this.avisos.ok('Recepción descartada.');
      await this.router.navigate(['/compras/recepciones']);
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async pdf(r: Recepcion): Promise<void> {
    try {
      await descargar(this.http, `/api/v1/compras/recepciones/${r.id}/factura-pdf`, undefined, r.archivoNombre ?? 'factura.pdf');
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
