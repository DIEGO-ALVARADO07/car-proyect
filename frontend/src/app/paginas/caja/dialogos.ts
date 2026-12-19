import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { METODOS_PAGO } from '../../core/textos';

export interface DatosMovimiento {
  tipo: 'retiro' | 'ingreso_otro';
}

export interface ResultadoMovimiento {
  tipo: 'retiro' | 'ingreso_otro';
  metodoPago: string;
  valor: number;
  descripcion: string;
}

/** RF-CAJ-02: retiro de dinero u otro ingreso, siempre con motivo. */
@Component({
  selector: 'app-dialogo-movimiento',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos.tipo === 'retiro' ? 'Retirar dinero de la caja' : 'Registrar otro ingreso' }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="formulario" id="movimiento" (ngSubmit)="guardar()">
        <mat-form-field>
          <mat-label>Valor</mat-label>
          <input matInput type="number" min="1" formControlName="valor" required />
        </mat-form-field>
        <mat-form-field>
          <mat-label>Método</mat-label>
          <mat-select formControlName="metodoPago">
            @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>Motivo</mat-label>
          <input matInput formControlName="descripcion" maxlength="200" required
            [placeholder]="datos.tipo === 'retiro' ? 'Ej.: consignación en el banco' : 'Ej.: base adicional'" />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="movimiento" type="submit" [disabled]="form.invalid">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; min-width: min(360px, 80vw); }`,
})
export class DialogoMovimiento {
  protected readonly datos = inject<DatosMovimiento>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoMovimiento, ResultadoMovimiento>);
  protected readonly metodos = METODOS_PAGO;
  protected readonly form = inject(FormBuilder).nonNullable.group({
    valor: [0, [Validators.required, Validators.min(1)]],
    metodoPago: ['efectivo'],
    descripcion: ['', [Validators.required, Validators.maxLength(200)]],
  });

  protected guardar(): void {
    if (this.form.invalid) return;
    this.ref.close({ tipo: this.datos.tipo, ...this.form.getRawValue() });
  }
}

export interface DatosCierre {
  efectivoEsperado: number;
}

export interface ResultadoCierre {
  efectivoContado: number;
  justificacion: string | null;
}

/** RF-CAJ-03: arqueo. Si lo contado no coincide con lo esperado, la justificación es obligatoria (RN-13). */
@Component({
  selector: 'app-dialogo-cierre',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, CurrencyPipe, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Cerrar la caja</h2>
    <mat-dialog-content>
      <p>Cuente el efectivo de la caja y escriba cuánto hay.</p>
      <p>Efectivo esperado: <strong>{{ datos.efectivoEsperado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong></p>
      <form [formGroup]="form" class="formulario" id="cierre" (ngSubmit)="guardar()">
        <mat-form-field>
          <mat-label>Efectivo contado</mat-label>
          <input matInput type="number" min="0" formControlName="efectivoContado" required />
        </mat-form-field>
        @if (diferencia() !== 0) {
          <p [class.negativo]="diferencia() < 0" [class.positivo]="diferencia() > 0">
            {{ diferencia() < 0 ? 'Faltante' : 'Sobrante' }} de {{ (diferencia() < 0 ? -diferencia() : diferencia()) | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}.
            Explique la diferencia; el Dueño recibirá un aviso.
          </p>
          <mat-form-field>
            <mat-label>Justificación</mat-label>
            <textarea matInput formControlName="justificacion" maxlength="300" rows="2"></textarea>
          </mat-form-field>
        }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="cierre" type="submit" [disabled]="!valido()">Cerrar la caja</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 12px; min-width: min(360px, 80vw); }`,
})
export class DialogoCierre {
  protected readonly datos = inject<DatosCierre>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoCierre, ResultadoCierre>);
  protected readonly form = inject(FormBuilder).group({
    efectivoContado: [null as number | null, [Validators.required, Validators.min(0)]],
    justificacion: [''],
  });
  private readonly valores = toSignal(this.form.valueChanges, { initialValue: this.form.value });
  protected readonly diferencia = computed(() => {
    const contado = this.valores().efectivoContado;
    return contado === null || contado === undefined ? 0 : Number(contado) - this.datos.efectivoEsperado;
  });
  protected readonly valido = computed(
    () => this.valores().efectivoContado !== null && (this.diferencia() === 0 || !!this.valores().justificacion?.trim()),
  );

  protected guardar(): void {
    if (!this.valido()) return;
    const { efectivoContado, justificacion } = this.form.getRawValue();
    this.ref.close({ efectivoContado: Number(efectivoContado), justificacion: this.diferencia() === 0 ? null : justificacion?.trim() || null });
  }
}
