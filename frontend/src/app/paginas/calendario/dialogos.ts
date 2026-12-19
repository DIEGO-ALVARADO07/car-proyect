import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { firstValueFrom, map } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { fechaIso, hoy } from '../../core/fechas';
import { CategoriaGasto, Obligacion, Ocurrencia, Pagina, Proveedor } from '../../core/modelos';
import { FRECUENCIAS_OBLIGACION, METODOS_PAGO } from '../../core/textos';

function fechaLocal(iso: string): Date {
  return new Date(`${iso}T00:00:00`);
}

/** RF-CAL-04: pagar un vencimiento; queda como gasto en el flujo de caja. */
@Component({
  selector: 'app-dialogo-pago',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, CurrencyPipe, DatePipe, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatDatepickerModule, MatSlideToggleModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Pagar: {{ o.nombre }}</h2>
    <mat-dialog-content>
      <p>Vence el {{ o.fechaVencimiento | date: 'mediumDate' }} · {{ o.monto | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</p>
      <form [formGroup]="form" id="pago" class="formulario" (ngSubmit)="aceptar()">
        <mat-form-field><mat-label>Valor pagado</mat-label><input matInput type="number" min="1" formControlName="montoPagado" required /></mat-form-field>
        <mat-form-field>
          <mat-label>Método</mat-label>
          <mat-select formControlName="metodoPago">
            @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>Fecha del pago</mat-label>
          <input matInput [matDatepicker]="selector" formControlName="fechaPago" [max]="hoy" />
          <mat-datepicker-toggle matIconSuffix [for]="selector" />
          <mat-datepicker #selector />
        </mat-form-field>
        @if (valores().metodoPago === 'efectivo') {
          <mat-slide-toggle formControlName="desdeCaja">Sale de mi caja abierta</mat-slide-toggle>
        }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="pago" type="submit" [disabled]="form.invalid">Registrar el pago</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 8px; width: min(380px, 76vw); }`,
})
export class DialogoPago {
  protected readonly o = inject<Ocurrencia>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoPago>);
  protected readonly metodos = METODOS_PAGO;
  protected readonly hoy = hoy();
  protected readonly form = inject(FormBuilder).group({
    montoPagado: [this.o.monto, [Validators.required, Validators.min(1)]],
    metodoPago: ['transferencia'],
    fechaPago: [hoy()],
    desdeCaja: [true],
  });
  protected readonly valores = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  protected aceptar(): void {
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    this.ref.close({
      montoPagado: Number(v.montoPagado),
      metodoPago: v.metodoPago,
      desdeCaja: v.metodoPago === 'efectivo' ? v.desdeCaja : false,
      fechaPago: v.fechaPago ? fechaIso(new Date(v.fechaPago)) : null,
    });
  }
}

/** RF-CAL-03: cambiar el monto o la fecha de UN vencimiento (por ejemplo, el recibo de luz de este mes). */
@Component({
  selector: 'app-dialogo-ajuste-ocurrencia',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatDatepickerModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Cambiar este vencimiento</h2>
    <mat-dialog-content>
      <p>{{ o.nombre }}. Solo cambia esta vez; los siguientes siguen igual.</p>
      <form [formGroup]="form" id="ajuste-ocurrencia" class="formulario" (ngSubmit)="aceptar()">
        <mat-form-field><mat-label>Monto</mat-label><input matInput type="number" min="0" formControlName="monto" required /></mat-form-field>
        <mat-form-field>
          <mat-label>Fecha de vencimiento</mat-label>
          <input matInput [matDatepicker]="selector" formControlName="fechaVencimiento" required />
          <mat-datepicker-toggle matIconSuffix [for]="selector" />
          <mat-datepicker #selector />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="ajuste-ocurrencia" type="submit" [disabled]="form.invalid">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 8px; width: min(360px, 76vw); }`,
})
export class DialogoAjusteOcurrencia {
  protected readonly o = inject<Ocurrencia>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DialogoAjusteOcurrencia>);
  protected readonly form = inject(FormBuilder).group({
    monto: [this.o.monto, [Validators.required, Validators.min(0)]],
    fechaVencimiento: [fechaLocal(this.o.fechaVencimiento), Validators.required],
  });

  protected aceptar(): void {
    if (this.form.invalid) return;
    const v = this.form.getRawValue();
    this.ref.close({ monto: Number(v.monto), fechaVencimiento: fechaIso(new Date(v.fechaVencimiento!)) });
  }
}

/** RF-CAL-01: algo que el negocio paga: una vez (un impuesto) o seguido (arriendo, servicios, nómina). */
@Component({
  selector: 'app-dialogo-obligacion',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatDatepickerModule, MatSlideToggleModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ actual ? 'Editar pago' : 'Pago nuevo del negocio' }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="obligacion" class="formulario" (ngSubmit)="guardar()">
        <mat-form-field class="doble"><mat-label>Nombre</mat-label><input matInput formControlName="nombre" required placeholder="Ej.: Arriendo del local" /></mat-form-field>
        <mat-form-field>
          <mat-label>Categoría</mat-label>
          <mat-select formControlName="categoriaGastoId" required>
            @for (c of categorias.value() ?? []; track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <mat-form-field><mat-label>Monto</mat-label><input matInput type="number" min="0" formControlName="montoEstimado" required /></mat-form-field>
        <mat-form-field>
          <mat-label>Se paga</mat-label>
          <mat-select formControlName="frecuencia">
            <mat-option [value]="null">Una sola vez</mat-option>
            @for (f of frecuencias; track f[0]) { <mat-option [value]="f[0]">{{ f[1] }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ valores().frecuencia ? 'Primer vencimiento' : 'Vence el' }}</mat-label>
          <input matInput [matDatepicker]="inicio" formControlName="fechaInicio" required />
          <mat-datepicker-toggle matIconSuffix [for]="inicio" />
          <mat-datepicker #inicio />
        </mat-form-field>
        @if (valores().frecuencia) {
          <mat-form-field>
            <mat-label>Hasta (opcional)</mat-label>
            <input matInput [matDatepicker]="fin" formControlName="fechaFin" />
            <mat-datepicker-toggle matIconSuffix [for]="fin" />
            <mat-datepicker #fin />
          </mat-form-field>
        }
        <mat-form-field>
          <mat-label>Proveedor (opcional)</mat-label>
          <mat-select formControlName="proveedorId">
            <mat-option [value]="null">Ninguno</mat-option>
            @for (p of proveedores.value() ?? []; track p.id) { <mat-option [value]="p.id">{{ p.nombre }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <mat-form-field><mat-label>Avisar con días de anticipación</mat-label><input matInput type="number" min="0" formControlName="diasAviso" /></mat-form-field>
        <mat-slide-toggle formControlName="notificarWhatsapp" class="doble">Avisarme también por WhatsApp</mat-slide-toggle>
        <mat-form-field class="doble"><mat-label>Notas (opcional)</mat-label><input matInput formControlName="descripcion" /></mat-form-field>
      </form>
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="obligacion" type="submit" [disabled]="form.invalid || guardando()">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 4px 12px; padding-top: 8px; width: min(480px, 76vw); }
    .doble { grid-column: 1 / -1; }
    @media (max-width: 600px) { .formulario { grid-template-columns: 1fr; } }
  `,
})
export class DialogoObligacion {
  protected readonly actual = inject<Obligacion | null>(MAT_DIALOG_DATA, { optional: true });
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoObligacion, Obligacion>);
  protected readonly frecuencias = Object.entries(FRECUENCIAS_OBLIGACION);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly categorias = rxResource({
    stream: () => this.http.get<CategoriaGasto[]>(api('/api/v1/gastos/categorias')).pipe(map(cs => cs.filter(c => c.activa))),
  });
  protected readonly proveedores = rxResource({
    stream: () =>
      this.http
        .get<Pagina<Proveedor>>(api('/api/v1/proveedores'), { params: new HttpParams().set('activo', true).set('tamano', 100) })
        .pipe(map(p => p.items)),
  });
  protected readonly form = inject(FormBuilder).group({
    nombre: [this.actual?.nombre ?? '', Validators.required],
    categoriaGastoId: [this.actual?.categoriaGastoId ?? (null as string | null), Validators.required],
    montoEstimado: [this.actual?.montoEstimado ?? (null as number | null), [Validators.required, Validators.min(0)]],
    frecuencia: [this.actual ? this.actual.frecuencia : ('mensual' as string | null)],
    fechaInicio: [this.actual ? fechaLocal(this.actual.fechaInicio) : hoy(), Validators.required],
    fechaFin: [this.actual?.fechaFin ? fechaLocal(this.actual.fechaFin) : (null as Date | null)],
    proveedorId: [this.actual?.proveedorId ?? (null as string | null)],
    diasAviso: [this.actual?.diasAviso ?? 3, Validators.min(0)],
    notificarWhatsapp: [this.actual?.notificarWhatsapp ?? false],
    descripcion: [this.actual?.descripcion ?? ''],
  });
  protected readonly valores = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const cuerpo = {
      nombre: v.nombre!.trim(),
      descripcion: v.descripcion?.trim() || null,
      categoriaGastoId: v.categoriaGastoId,
      proveedorId: v.proveedorId,
      montoEstimado: Number(v.montoEstimado),
      tipo: v.frecuencia ? 'recurrente' : 'unica',
      frecuencia: v.frecuencia,
      fechaInicio: fechaIso(new Date(v.fechaInicio!)),
      fechaFin: v.frecuencia && v.fechaFin ? fechaIso(new Date(v.fechaFin)) : null,
      diasAviso: Number(v.diasAviso ?? 3),
      notificarWhatsapp: v.notificarWhatsapp,
    };
    try {
      this.ref.close(
        this.actual
          ? await firstValueFrom(this.http.put<Obligacion>(api(`/api/v1/calendario/obligaciones/${this.actual.id}`), cuerpo))
          : await firstValueFrom(this.http.post<Obligacion>(api('/api/v1/calendario/obligaciones'), cuerpo)),
      );
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}
