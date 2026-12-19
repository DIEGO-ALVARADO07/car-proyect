import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { api } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';

export interface Compatibilidad {
  id: string;
  marcaVehiculo: string;
  lineaModelo: string | null;
  anioDesde: number | null;
  anioHasta: number | null;
  motor: string | null;
  nota: string | null;
}

interface CambioPrecio {
  id: string;
  precioAnterior: number | null;
  precioNuevo: number | null;
  costoAnterior: number | null;
  costoNuevo: number | null;
  origen: 'manual' | 'importacion' | 'recepcion';
  fecha: string;
}

const ORIGENES: Record<string, string> = { manual: 'A mano', importacion: 'Importación', recepcion: 'Recepción de compra' };

/** Un vehículo en el que sirve el repuesto: marca, línea, años y motor. */
@Component({
  selector: 'app-dialogo-compatibilidad',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos ? 'Corregir vehículo' : 'Vehículo compatible' }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="compatibilidad" class="formulario" (ngSubmit)="guardar()">
        <mat-form-field><mat-label>Marca del vehículo</mat-label><input matInput formControlName="marcaVehiculo" required placeholder="Chevrolet" /></mat-form-field>
        <mat-form-field><mat-label>Línea o modelo</mat-label><input matInput formControlName="lineaModelo" placeholder="Spark GT" /></mat-form-field>
        <mat-form-field><mat-label>Desde el año</mat-label><input matInput type="number" min="1950" formControlName="anioDesde" /></mat-form-field>
        <mat-form-field><mat-label>Hasta el año</mat-label><input matInput type="number" min="1950" formControlName="anioHasta" /></mat-form-field>
        <mat-form-field><mat-label>Motor</mat-label><input matInput formControlName="motor" placeholder="1.2" /></mat-form-field>
        <mat-form-field><mat-label>Nota</mat-label><input matInput formControlName="nota" /></mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="compatibilidad" type="submit" [disabled]="form.invalid">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 4px 12px; padding-top: 8px; width: min(440px, 76vw); }`,
})
export class DialogoCompatibilidad {
  protected readonly datos = inject<Compatibilidad | null>(MAT_DIALOG_DATA, { optional: true });
  private readonly ref = inject(MatDialogRef<DialogoCompatibilidad>);
  protected readonly form = inject(FormBuilder).group({
    marcaVehiculo: [this.datos?.marcaVehiculo ?? '', Validators.required],
    lineaModelo: [this.datos?.lineaModelo ?? ''],
    anioDesde: [this.datos?.anioDesde ?? (null as number | null)],
    anioHasta: [this.datos?.anioHasta ?? (null as number | null)],
    motor: [this.datos?.motor ?? ''],
    nota: [this.datos?.nota ?? ''],
  });

  protected guardar(): void {
    const v = this.form.getRawValue();
    const vacio = (t: string | null | undefined) => t?.trim() || null;
    this.ref.close({
      marcaVehiculo: v.marcaVehiculo!.trim(),
      lineaModelo: vacio(v.lineaModelo),
      anioDesde: v.anioDesde ? Number(v.anioDesde) : null,
      anioHasta: v.anioHasta ? Number(v.anioHasta) : null,
      motor: vacio(v.motor),
      nota: vacio(v.nota),
    });
  }
}

/** RF-CAT-07: vehículos en los que sirve el repuesto. La búsqueda para vender los usa ("pastillas spark 2015"). */
@Component({
  selector: 'app-compatibilidades',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatButtonModule, MatIconModule],
  template: `
    <div class="titulo">
      <h2 class="subtitulo">Vehículos compatibles</h2>
      @if (puedeGestionar()) { <button mat-stroked-button (click)="editar(null)"><mat-icon>add</mat-icon> Agregar vehículo</button> }
    </div>
    @for (c of lista.value() ?? []; track c.id) {
      <div class="fila">
        <div class="crece">
          <strong>{{ c.marcaVehiculo }} {{ c.lineaModelo }}</strong> {{ anios(c) }} @if (c.motor) { · motor {{ c.motor }} }
          @if (c.nota) { <br /><small>{{ c.nota }}</small> }
        </div>
        @if (puedeGestionar()) {
          <button mat-icon-button (click)="editar(c)" aria-label="Corregir el vehículo"><mat-icon>edit</mat-icon></button>
          <button mat-icon-button (click)="quitar(c)" aria-label="Quitar el vehículo"><mat-icon>delete</mat-icon></button>
        }
      </div>
    } @empty {
      <p class="vacio">Sin vehículos: agréguelos para que el producto aparezca al buscar por carro.</p>
    }
  `,
  styles: `
    .titulo { display: flex; align-items: center; gap: 16px; margin: 24px 0 8px; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 0; flex: 1; }
    .fila { display: flex; align-items: center; gap: 8px; padding: 6px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .crece { flex: 1; }
    small, .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Compatibilidades {
  readonly productoId = input.required<string>();
  readonly puedeGestionar = input(false);

  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);

  protected readonly lista = rxResource({
    params: () => this.productoId(),
    stream: ({ params }) => this.http.get<Compatibilidad[]>(api(`/api/v1/productos/${params}/compatibilidades`)),
  });

  protected anios(c: Compatibilidad): string {
    if (c.anioDesde && c.anioHasta) return c.anioDesde === c.anioHasta ? `${c.anioDesde}` : `${c.anioDesde}–${c.anioHasta}`;
    if (c.anioDesde) return `desde ${c.anioDesde}`;
    if (c.anioHasta) return `hasta ${c.anioHasta}`;
    return '';
  }

  protected async editar(c: Compatibilidad | null): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open(DialogoCompatibilidad, { data: c }).afterClosed());
    if (!r) return;
    const ruta = `/api/v1/productos/${this.productoId()}/compatibilidades`;
    try {
      await firstValueFrom(c ? this.http.put(api(`${ruta}/${c.id}`), r) : this.http.post(api(ruta), r));
      this.avisos.ok(c ? 'Vehículo corregido.' : 'Vehículo agregado.');
      this.lista.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async quitar(c: Compatibilidad): Promise<void> {
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: { titulo: 'Quitar el vehículo', mensaje: `${c.marcaVehiculo} ${c.lineaModelo ?? ''} deja de aparecer como compatible.`, boton: 'Quitar' },
        })
        .afterClosed(),
    );
    if (!si) return;
    try {
      await firstValueFrom(this.http.delete(api(`/api/v1/productos/${this.productoId()}/compatibilidades/${c.id}`)));
      this.lista.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}

/** RF-CAT-08: cada cambio de precio o costo, de dónde vino y cuándo. */
@Component({
  selector: 'app-historial-precios',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CurrencyPipe, DatePipe],
  template: `
    <h2 class="subtitulo">Historial de precio y costo</h2>
    <div class="tabla-ancha">
      <table class="tabla">
        <thead><tr><th>Fecha</th><th>Origen</th><th class="numero">Precio</th><th class="numero">Costo</th></tr></thead>
        <tbody>
          @for (h of historial.value() ?? []; track h.id) {
            <tr>
              <td>{{ h.fecha | date: 'd MMM y, h:mm a' }}</td>
              <td>{{ origenes[h.origen] ?? h.origen }}</td>
              <td class="numero">
                @if (h.precioNuevo !== h.precioAnterior) {
                  <span class="antes">{{ valor(h.precioAnterior) }}</span> → {{ h.precioNuevo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}
                } @else { — }
              </td>
              <td class="numero">
                @if (h.costoNuevo !== h.costoAnterior) {
                  <span class="antes">{{ valor(h.costoAnterior) }}</span> → {{ h.costoNuevo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}
                } @else { — }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="4" class="vacio">Sin cambios registrados.</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; white-space: nowrap; }
    .antes { color: var(--mat-sys-on-surface-variant); text-decoration: line-through; }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 12px; }
  `,
})
export class HistorialPrecios {
  readonly productoId = input.required<string>();
  private readonly http = inject(HttpClient);
  protected readonly origenes = ORIGENES;

  protected readonly historial = rxResource({
    params: () => this.productoId(),
    stream: ({ params }) => this.http.get<CambioPrecio[]>(api(`/api/v1/productos/${params}/historial-precios`)),
  });

  protected valor(v: number | null): string {
    return v === null ? 'sin valor' : `$ ${v.toLocaleString('es-CO')}`;
  }
}
