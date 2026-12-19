import { Clipboard } from '@angular/cdk/clipboard';
import { CurrencyPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { fechaIso, hoy } from '../../core/fechas';
import { ComprobanteAbono } from '../../core/modelos';
import { CANALES_GESTION, METODOS_PAGO, RESULTADOS_GESTION } from '../../core/textos';

export interface DatosAbono {
  saldo: number;
  vencido: number;
}

export interface ResultadoAbono {
  valor: number;
  metodoPago: string;
  referencia: string | null;
  notas: string | null;
}

/** RF-CAR-07: abono a un crédito. Se aplica a la cuota más antigua y entra a la caja abierta. */
@Component({
  selector: 'app-dialogo-abono',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, CurrencyPipe, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Registrar abono</h2>
    <mat-dialog-content>
      <p>Saldo: <strong>{{ datos.saldo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong>
        @if (datos.vencido > 0) { · vencido <strong class="negativo">{{ datos.vencido | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong> }</p>
      <form [formGroup]="form" id="abono" class="formulario" (ngSubmit)="guardar()">
        <mat-form-field>
          <mat-label>Valor</mat-label>
          <input matInput type="number" min="1" [max]="datos.saldo" formControlName="valor" required />
          @if (datos.vencido > 0) { <button mat-button matSuffix type="button" (click)="form.controls.valor.setValue(datos.vencido)">Lo vencido</button> }
        </mat-form-field>
        <mat-form-field>
          <mat-label>Método</mat-label>
          <mat-select formControlName="metodoPago">
            @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
          </mat-select>
        </mat-form-field>
        @if (form.value.metodoPago !== 'efectivo') {
          <mat-form-field>
            <mat-label>Referencia (opcional)</mat-label>
            <input matInput formControlName="referencia" maxlength="60" />
          </mat-form-field>
        }
        <mat-form-field>
          <mat-label>Notas (opcional)</mat-label>
          <input matInput formControlName="notas" maxlength="300" />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="abono" type="submit" [disabled]="form.invalid">Registrar abono</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 12px; min-width: min(380px, 80vw); }`,
})
export class DialogoAbono {
  protected readonly datos = inject<DatosAbono>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoAbono, ResultadoAbono>);
  protected readonly metodos = METODOS_PAGO;
  protected readonly form = inject(FormBuilder).nonNullable.group({
    valor: [0, [Validators.required, Validators.min(1), Validators.max(this.datos.saldo)]],
    metodoPago: ['efectivo'],
    referencia: [''],
    notas: [''],
  });

  protected guardar(): void {
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    this.ref.close({
      valor: Number(v.valor),
      metodoPago: v.metodoPago,
      referencia: v.metodoPago === 'efectivo' ? null : v.referencia.trim() || null,
      notas: v.notas.trim() || null,
    });
  }
}

export interface ResultadoGestion {
  canal: string;
  resultado: string;
  fechaPromesaPago: string | null;
  valorPromesa: number | null;
  nota: string | null;
}

/** RF-CAR-09: cada contacto con el cliente para cobrar, con su resultado y la promesa de pago. */
@Component({
  selector: 'app-dialogo-gestion',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatDatepickerModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Registrar gestión de cobro</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="gestion" class="formulario" (ngSubmit)="guardar()">
        <div class="fila">
          <mat-form-field class="crece">
            <mat-label>Canal</mat-label>
            <mat-select formControlName="canal">
              @for (c of canales; track c.valor) { <mat-option [value]="c.valor">{{ c.texto }}</mat-option> }
            </mat-select>
          </mat-form-field>
          <mat-form-field class="crece">
            <mat-label>Resultado</mat-label>
            <mat-select formControlName="resultado">
              @for (r of resultados; track r.valor) { <mat-option [value]="r.valor">{{ r.texto }}</mat-option> }
            </mat-select>
          </mat-form-field>
        </div>
        @if (promesa()) {
          <div class="fila">
            <mat-form-field class="crece">
              <mat-label>Pagará el</mat-label>
              <input matInput [matDatepicker]="selector" formControlName="fechaPromesaPago" [min]="hoy" required />
              <mat-datepicker-toggle matIconSuffix [for]="selector" />
              <mat-datepicker #selector />
            </mat-form-field>
            <mat-form-field class="crece">
              <mat-label>Valor prometido</mat-label>
              <input matInput type="number" min="0" formControlName="valorPromesa" />
            </mat-form-field>
          </div>
        }
        <mat-form-field>
          <mat-label>Nota</mat-label>
          <textarea matInput formControlName="nota" rows="2" maxlength="500"></textarea>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="gestion" type="submit" [disabled]="!valido() || form.invalid">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; min-width: min(440px, 80vw); }
    .fila { display: flex; gap: 12px; flex-wrap: wrap; }
    .crece { flex: 1 1 160px; }
  `,
})
export class DialogoGestion {
  private readonly ref = inject(MatDialogRef<DialogoGestion, ResultadoGestion>);
  protected readonly canales = CANALES_GESTION;
  protected readonly resultados = RESULTADOS_GESTION;
  protected readonly hoy = hoy();
  protected readonly form = inject(FormBuilder).group({
    canal: ['llamada'],
    resultado: ['contactado'],
    fechaPromesaPago: [null as Date | null],
    valorPromesa: [null as number | null],
    nota: [''],
  });
  private readonly valores = toSignal(this.form.valueChanges, { initialValue: this.form.value });
  protected readonly promesa = computed(() => this.valores().resultado === 'promesa_pago');
  protected readonly valido = computed(() => !this.promesa() || !!this.valores().fechaPromesaPago);

  protected guardar(): void {
    if (!this.valido() || this.form.invalid) return;
    const v = this.form.getRawValue();
    const promesa = v.resultado === 'promesa_pago';
    this.ref.close({
      canal: v.canal!,
      resultado: v.resultado!,
      fechaPromesaPago: promesa && v.fechaPromesaPago ? fechaIso(new Date(v.fechaPromesaPago)) : null,
      valorPromesa: promesa && v.valorPromesa ? Number(v.valorPromesa) : null,
      nota: v.nota?.trim() || null,
    });
  }
}

/** RF-CAR-08: comprobante del abono para copiar, imprimir o enviar por WhatsApp desde el celular. */
@Component({
  selector: 'app-dialogo-comprobante',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatIconModule],
  template: `
    <h2 mat-dialog-title>Comprobante {{ c.numero }}</h2>
    <mat-dialog-content>
      <pre class="texto">{{ c.texto }}</pre>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button (click)="copiar()"><mat-icon>content_copy</mat-icon> Copiar</button>
      @if (c.enlaceWhatsapp) {
        <a mat-button [href]="c.enlaceWhatsapp" target="_blank" rel="noopener"><mat-icon>chat</mat-icon> WhatsApp</a>
      }
      <button mat-flat-button mat-dialog-close>Listo</button>
    </mat-dialog-actions>
  `,
  styles: `.texto { white-space: pre-wrap; font: var(--mat-sys-body-medium); background: var(--mat-sys-surface-container); padding: 12px; border-radius: 8px; margin: 0; min-width: min(380px, 80vw); }`,
})
export class DialogoComprobante {
  protected readonly c = inject<ComprobanteAbono>(MAT_DIALOG_DATA);
  private readonly portapapeles = inject(Clipboard);

  protected copiar(): void {
    this.portapapeles.copy(this.c.texto);
  }
}
