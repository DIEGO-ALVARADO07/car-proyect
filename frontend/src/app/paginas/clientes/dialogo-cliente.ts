import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { consulta } from '../../core/consulta';
import { Cliente, ClienteResumen } from '../../core/modelos';

export interface DatosCliente {
  /** Para editar; sin él se crea uno nuevo. */
  cliente?: Cliente;
  /** Pedir también correo, dirección, ciudad y notas. */
  completo?: boolean;
}

/**
 * Crear un cliente (sin datos) o editar uno (con el cliente). Ninguna autorización viene marcada: la
 * marca el vendedor cuando el cliente acepta (Ley 1581), y cada canal de cobro tiene la suya (Ley 2300).
 * La API guarda quién la registró, cuándo y el texto que se muestra aquí.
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
              <mat-option value="pas">Pasaporte</mat-option>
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
        <section class="autorizacion" aria-label="Autorizaciones del cliente">
          @if (texto.value(); as t) { <p class="texto"><strong>Léale o muéstrele al cliente:</strong> «{{ t.texto }}»</p> }
          <mat-checkbox formControlName="autorizaDatos">El cliente autoriza el uso de sus datos</mat-checkbox>
          @if (!autoriza()) {
            <p class="nota">Márquela solo si aceptó. La ley la pide para guardar los datos de una persona, y sin ella no puede comprar a crédito.</p>
          }
          <div class="canales" role="group" aria-labelledby="canales">
            <span id="canales">Acepta que le recordemos sus pagos por:</span>
            <mat-checkbox formControlName="autorizaWhatsapp">WhatsApp</mat-checkbox>
            <mat-checkbox formControlName="autorizaLlamada">Llamada</mat-checkbox>
            @if (completo) { <mat-checkbox formControlName="autorizaEmail">Correo</mat-checkbox> }
          </div>
          @if (autoriza()) { <p class="nota">Para marcar un canal, escriba primero el número o el correo.</p> }
        </section>
        @if (error()) { <p class="negativo">{{ error() }}</p> }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="cliente" type="submit" [disabled]="form.invalid || guardando()">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; min-width: min(460px, 72vw); }
    .fila { display: flex; gap: 12px; flex-wrap: wrap; }
    .tipo { width: 140px; }
    .crece { flex: 1 1 160px; }
    .autorizacion { display: flex; flex-direction: column; gap: 4px; padding: 12px; border-radius: 8px; background: var(--mat-sys-surface-container); max-width: 560px; }
    .texto { margin: 0 0 4px; font: var(--mat-sys-body-medium); }
    .canales { display: flex; flex-wrap: wrap; align-items: center; gap: 0 12px; }
    .canales span { flex-basis: 100%; margin-top: 8px; }
    .nota { margin: 0; font: var(--mat-sys-body-small); color: var(--mat-sys-on-surface-variant); }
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
  protected readonly texto = consulta({ stream: () => this.http.get<{ texto: string }>(api('/api/v1/clientes/texto-autorizacion')) });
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
    autorizaDatos: [this.cliente?.autorizaDatos ?? false],
    autorizaWhatsapp: [this.cliente?.autorizaWhatsapp ?? false],
    autorizaLlamada: [this.cliente?.autorizaLlamada ?? false],
    autorizaEmail: [this.cliente?.autorizaEmail ?? false],
  });
  private readonly valores = toSignal(this.form.valueChanges);
  protected readonly autoriza = computed(() => (this.valores(), this.form.controls.autorizaDatos.value));

  constructor() {
    this.ajustarCanales();
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.ajustarCanales());
  }

  /** Un canal se puede marcar con la autorización de datos y a dónde llamar o escribir (la API lo exige igual). */
  private ajustarCanales(): void {
    const v = this.form.getRawValue();
    const { autorizaWhatsapp, autorizaLlamada, autorizaEmail } = this.form.controls;
    const canales: [FormControl<boolean>, string][] = [[autorizaWhatsapp, v.whatsapp], [autorizaLlamada, v.telefono], [autorizaEmail, v.email]];
    for (const [canal, destino] of canales) {
      if (!v.autorizaDatos && canal.value) canal.setValue(false, { emitEvent: false });
      if (v.autorizaDatos && destino.trim()) canal.enable({ emitEvent: false });
      else canal.disable({ emitEvent: false });
    }
  }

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
