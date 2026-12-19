import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Cliente, ClienteResumen } from '../../core/modelos';

export interface DatosCliente {
  /** Para editar; sin él se crea uno nuevo. */
  cliente?: Cliente;
  /** Pedir también correo, dirección, ciudad y notas. */
  completo?: boolean;
}

/**
 * Crear un cliente (sin datos) o editar uno (con el cliente). Para dar crédito debe autorizar el
 * tratamiento de datos (Ley 1581); los recordatorios por WhatsApp necesitan su propia autorización.
 */
@Component({
  selector: 'app-dialogo-cliente',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ editando ? 'Editar cliente' : 'Cliente nuevo' }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="cliente" class="formulario" (ngSubmit)="guardar()">
        <div class="fila">
          <mat-form-field class="tipo">
            <mat-label>Tipo</mat-label>
            <mat-select formControlName="tipoDocumento">
              <mat-option value="cc">CC</mat-option>
              <mat-option value="nit">NIT</mat-option>
              <mat-option value="ce">CE</mat-option>
              <mat-option value="pasaporte">Pasaporte</mat-option>
            </mat-select>
          </mat-form-field>
          <mat-form-field class="crece">
            <mat-label>Número de documento</mat-label>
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
        @if (completo) {
          <mat-form-field>
            <mat-label>Correo</mat-label>
            <input matInput formControlName="email" type="email" />
          </mat-form-field>
          <div class="fila">
            <mat-form-field class="crece">
              <mat-label>Dirección</mat-label>
              <input matInput formControlName="direccion" />
            </mat-form-field>
            <mat-form-field class="crece">
              <mat-label>Ciudad</mat-label>
              <input matInput formControlName="ciudad" />
            </mat-form-field>
          </div>
          <mat-form-field>
            <mat-label>Notas</mat-label>
            <input matInput formControlName="notas" maxlength="300" />
          </mat-form-field>
        }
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
    .formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; min-width: min(460px, 80vw); }
    .fila { display: flex; gap: 12px; flex-wrap: wrap; }
    .tipo { width: 140px; }
    .crece { flex: 1 1 160px; }
  `,
})
export class DialogoCliente {
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoCliente, ClienteResumen | Cliente>);
  private readonly datos = inject<DatosCliente | null>(MAT_DIALOG_DATA, { optional: true });
  private readonly cliente = this.datos?.cliente;
  protected readonly editando = !!this.cliente;
  /** Desde la venta se piden solo los datos esenciales; en Clientes, todos. */
  protected readonly completo = this.editando || !!this.datos?.completo;
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    tipoDocumento: [this.cliente?.tipoDocumento ?? 'cc'],
    numeroDocumento: [this.cliente?.numeroDocumento ?? '', Validators.required],
    nombre: [this.cliente?.nombre ?? '', Validators.required],
    telefono: [this.cliente?.telefono ?? ''],
    whatsapp: [this.cliente?.whatsapp ?? ''],
    email: [this.cliente?.email ?? '', Validators.email],
    direccion: [this.cliente?.direccion ?? ''],
    ciudad: [this.cliente?.ciudad ?? ''],
    notas: [this.cliente?.notas ?? ''],
    autorizaDatos: [this.cliente?.autorizaDatos ?? true],
    autorizaWhatsapp: [this.cliente?.autorizaWhatsapp ?? false],
  });

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const vacio = (t: string) => t.trim() || null;
    const cuerpo = {
      ...v,
      telefono: vacio(v.telefono),
      whatsapp: vacio(v.whatsapp),
      email: vacio(v.email),
      direccion: vacio(v.direccion),
      ciudad: vacio(v.ciudad),
      notas: vacio(v.notas),
    };
    try {
      const guardado = this.cliente
        ? await firstValueFrom(this.http.put<Cliente>(api(`/api/v1/clientes/${this.cliente.id}`), cuerpo))
        : await firstValueFrom(this.http.post<Cliente>(api('/api/v1/clientes'), cuerpo));
      this.ref.close(guardado);
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}
