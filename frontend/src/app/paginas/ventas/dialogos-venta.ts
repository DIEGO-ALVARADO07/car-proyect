import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MetodoPago, Venta } from '../../core/modelos';
import { METODOS_PAGO } from '../../core/textos';

export interface DatosTexto {
  titulo: string;
  mensaje: string;
  etiqueta: string;
  boton: string;
  peligro?: boolean;
}

/** Pide un texto obligatorio: el motivo de una anulación, el número de la factura… */
@Component({
  selector: 'app-dialogo-texto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos.titulo }}</h2>
    <mat-dialog-content>
      <p>{{ datos.mensaje }}</p>
      <mat-form-field class="ancho">
        <mat-label>{{ datos.etiqueta }}</mat-label>
        <input matInput [formControl]="texto" maxlength="300" (keydown.enter)="aceptar()" />
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button [class.peligro]="datos.peligro" [disabled]="texto.invalid" (click)="aceptar()">{{ datos.boton }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .ancho { width: 100%; min-width: min(380px, 80vw); }
    .peligro { background: var(--mat-sys-error); color: var(--mat-sys-on-error); }
  `,
})
export class DialogoTexto {
  protected readonly datos = inject<DatosTexto>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoTexto, string>);
  protected readonly texto = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/\S/)] });

  protected aceptar(): void {
    if (this.texto.valid) this.ref.close(this.texto.value.trim());
  }
}

export interface DatosDevolucion {
  venta: Venta;
  /** Cantidad ya devuelta por línea. */
  devuelto: Record<string, number>;
}

export interface ResultadoDevolucion {
  motivo: string;
  reintegraStock: boolean;
  metodoReembolso: MetodoPago;
  lineas: { lineaId: string; cantidad: number }[];
}

/** RF-VEN-13: devolución parcial o total. El valor lo calcula la API con el precio pagado de cada línea. */
@Component({
  selector: 'app-dialogo-devolucion',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, CurrencyPipe, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Devolución de la venta {{ datos.venta.numero }}</h2>
    <mat-dialog-content>
      <table class="lineas">
        <thead><tr><th>Producto</th><th class="numero">Vendido</th><th class="numero">Devolver</th></tr></thead>
        <tbody>
          @for (l of datos.venta.lineas; track l.id) {
            <tr>
              <td>{{ l.referencia }} {{ l.descripcion }}</td>
              <td class="numero">{{ l.cantidad - (datos.devuelto[l.id] ?? 0) }}</td>
              <td class="numero">
                <input class="celda" type="number" min="0" [max]="l.cantidad - (datos.devuelto[l.id] ?? 0)" [value]="cantidades()[l.id] ?? 0"
                  [disabled]="l.cantidad - (datos.devuelto[l.id] ?? 0) <= 0" (change)="cambiar(l.id, l.cantidad - (datos.devuelto[l.id] ?? 0), $event)"
                  [attr.aria-label]="'Devolver ' + l.referencia" />
              </td>
            </tr>
          }
        </tbody>
      </table>
      <p>Valor aproximado: <strong>{{ valor() | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong>
        @if (datos.venta.tipo === 'credito') { (primero baja el saldo del crédito; si sobra, se devuelve) }</p>
      <mat-form-field class="ancho">
        <mat-label>Motivo</mat-label>
        <input matInput [formControl]="motivo" maxlength="300" placeholder="Ej.: no era la referencia del carro" />
      </mat-form-field>
      <mat-form-field class="ancho">
        <mat-label>Devolver el dinero en</mat-label>
        <mat-select [formControl]="metodo">
          @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <mat-checkbox [formControl]="reintegra">El producto vuelve al inventario (está en buen estado)</mat-checkbox>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button [disabled]="!valido()" (click)="aceptar()">Registrar devolución</button>
    </mat-dialog-actions>
  `,
  styles: `
    .lineas { width: 100%; border-collapse: collapse; margin-bottom: 12px; }
    .lineas th, .lineas td { padding: 4px 6px; text-align: left; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .lineas .numero { text-align: right; }
    .celda { width: 70px; text-align: right; padding: 4px; font: inherit; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; background: transparent; color: inherit; }
    .ancho { width: 100%; }
  `,
})
export class DialogoDevolucion {
  protected readonly datos = inject<DatosDevolucion>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoDevolucion, ResultadoDevolucion>);
  protected readonly metodos = METODOS_PAGO;
  protected readonly cantidades = signal<Record<string, number>>({});
  protected readonly motivo = new FormControl('', { nonNullable: true });
  protected readonly metodo = new FormControl<MetodoPago>('efectivo', { nonNullable: true });
  protected readonly reintegra = new FormControl(true, { nonNullable: true });
  private readonly textoMotivo = signal('');

  protected readonly valor = computed(() =>
    this.datos.venta.lineas.reduce((s, l) => s + (l.subtotal / l.cantidad) * (this.cantidades()[l.id] ?? 0), 0),
  );
  protected readonly valido = computed(() => this.valor() > 0 && this.textoMotivo().trim().length > 0);

  constructor() {
    this.motivo.valueChanges.subscribe(v => this.textoMotivo.set(v));
  }

  protected cambiar(lineaId: string, maximo: number, e: Event): void {
    const input = e.target as HTMLInputElement;
    const valor = Math.min(maximo, Math.max(0, Number(input.value) || 0));
    input.value = String(valor);
    this.cantidades.update(c => ({ ...c, [lineaId]: valor }));
  }

  protected aceptar(): void {
    if (!this.valido()) return;
    this.ref.close({
      motivo: this.motivo.value.trim(),
      reintegraStock: this.reintegra.value,
      metodoReembolso: this.metodo.value,
      lineas: Object.entries(this.cantidades())
        .filter(([, c]) => c > 0)
        .map(([lineaId, cantidad]) => ({ lineaId, cantidad })),
    });
  }
}
