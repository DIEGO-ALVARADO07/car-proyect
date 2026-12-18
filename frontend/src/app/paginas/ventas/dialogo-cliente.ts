import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { ClienteResumen } from '../../core/modelos';

/** Cliente nuevo desde la venta. Para dar crédito debe autorizar el tratamiento de datos (Ley 1581). */
@Component({
  selector: 'app-dialogo-cliente',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Cliente nuevo</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="cliente" class="formulario" (ngSubmit)="guardar()">
        <div class="fila">
          <mat-form-field class="tipo">
            <mat-label>Documento</mat-label>
            <mat-select formControlName="tipoDocumento">
              <mat-option value="cc">CC</mat-option>
              <mat-option value="nit">NIT</mat-option>
              <mat-option value="ce">CE</mat-option>
              <mat-option value="pasaporte">Pasaporte</mat-option>
            </mat-select>
          </mat-form-field>
          <mat-form-field class="crece">
            <mat-label>Número</mat-label>
            <input matInput formControlName="numeroDocumento" required />
          </mat-form-field>
        </div>
        <mat-form-field>
          <mat-label>Nombre</mat-label>
          <input matInput formControlName="nombre" required />
        </mat-form-field>
        <div class="fila">
          <mat-form-field class="crece">
            <mat-label>Teléfono</mat-label>
            <input matInput formControlName="telefono" type="tel" />
          </mat-form-field>
          <mat-form-field class="crece">
            <mat-label>WhatsApp</mat-label>
            <input matInput formControlName="whatsapp" type="tel" />
          </mat-form-field>
        </div>
        <mat-checkbox formControlName="autorizaDatos">Autoriza el tratamiento de sus datos (necesario para crédito)</mat-checkbox>
        <mat-checkbox formControlName="autorizaWhatsapp">Acepta recordatorios de pago por WhatsApp</mat-checkbox>
        @if (error()) { <p class="negativo">{{ error() }}</p> }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="cliente" type="submit" [disabled]="form.invalid || guardando()">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; min-width: min(440px, 80vw); }
    .fila { display: flex; gap: 12px; flex-wrap: wrap; }
    .tipo { width: 130px; }
    .crece { flex: 1 1 160px; }
  `,
})
export class DialogoCliente {
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoCliente, ClienteResumen>);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    tipoDocumento: ['cc'],
    numeroDocumento: ['', Validators.required],
    nombre: ['', Validators.required],
    telefono: [''],
    whatsapp: [''],
    autorizaDatos: [true],
    autorizaWhatsapp: [false],
  });

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    try {
      const v = this.form.getRawValue();
      const cliente = await firstValueFrom(
        this.http.post<ClienteResumen>(api('/api/v1/clientes'), { ...v, telefono: v.telefono || null, whatsapp: v.whatsapp || null }),
      );
      this.ref.close(cliente);
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}
