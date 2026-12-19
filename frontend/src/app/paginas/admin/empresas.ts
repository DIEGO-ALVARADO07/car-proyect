import { Clipboard } from '@angular/cdk/clipboard';
import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { debounceTime, distinctUntilChanged, firstValueFrom, map, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { EmpresaAdmin } from '../../core/modelos';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';

/** Contraseña inicial al azar para el Dueño: 12 caracteres con letras y números. Se le entrega y la cambia. */
function claveInicial(): string {
  const letras = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ';
  const numeros = '23456789';
  const todos = letras + numeros;
  const azar = (n: number) => crypto.getRandomValues(new Uint32Array(1))[0] % n;
  const partes = [letras[azar(letras.length)], numeros[azar(numeros.length)]];
  while (partes.length < 12) partes.push(todos[azar(todos.length)]);
  return partes.sort(() => azar(3) - 1).join('');
}

/** RF-PLT-01, 02: alta de una empresa con su sucursal principal y su usuario Dueño. */
@Component({
  selector: 'app-dialogo-empresa',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule, MatIconModule, MatTooltipModule],
  template: `
    <h2 mat-dialog-title>Empresa nueva</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="empresa" class="formulario" (ngSubmit)="crear()">
        <h3 class="doble">Negocio</h3>
        <mat-form-field class="doble"><mat-label>Nombre comercial</mat-label><input matInput formControlName="nombreComercial" required /></mat-form-field>
        <mat-form-field><mat-label>NIT</mat-label><input matInput formControlName="nit" /></mat-form-field>
        <mat-form-field><mat-label>Razón social</mat-label><input matInput formControlName="razonSocial" /></mat-form-field>
        <mat-form-field><mat-label>Correo de contacto</mat-label><input matInput type="email" formControlName="emailContacto" /></mat-form-field>
        <mat-form-field><mat-label>Teléfono de contacto</mat-label><input matInput type="tel" formControlName="telefonoContacto" /></mat-form-field>
        <mat-form-field>
          <mat-label>Plan</mat-label>
          <mat-select formControlName="planCodigo">
            <mat-option value="BASICO">Básico (3 usuarios, 1 sucursal)</mat-option>
            <mat-option value="PRO">Pro (10 usuarios, 3 sucursales)</mat-option>
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>Tipo de negocio</mat-label>
          <mat-select formControlName="plantillaCodigo">
            <mat-option value="REPUESTOS_AUTO">Repuestos automotrices</mat-option>
            <mat-option value="GENERICO">Comercio general</mat-option>
          </mat-select>
        </mat-form-field>
        <mat-form-field class="doble"><mat-label>Nombre de la sucursal principal</mat-label><input matInput formControlName="nombreSucursal" placeholder="Principal" /></mat-form-field>
        <h3 class="doble">Dueño</h3>
        <mat-form-field><mat-label>Nombre</mat-label><input matInput formControlName="duenoNombre" required /></mat-form-field>
        <mat-form-field><mat-label>Correo (para entrar)</mat-label><input matInput type="email" formControlName="duenoEmail" required /></mat-form-field>
        <mat-form-field class="doble">
          <mat-label>Contraseña inicial</mat-label>
          <input matInput formControlName="duenoPassword" required autocomplete="off" />
          <button mat-icon-button matSuffix type="button" (click)="generar()" matTooltip="Generar otra" aria-label="Generar otra contraseña"><mat-icon>casino</mat-icon></button>
          <mat-hint>Entréguesela al Dueño por un canal privado; él la cambia en Mi cuenta.</mat-hint>
        </mat-form-field>
      </form>
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="empresa" type="submit" [disabled]="form.invalid || guardando()">Crear empresa</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 4px 12px; width: min(500px, 76vw); }
    .doble { grid-column: 1 / -1; }
    h3 { font: var(--mat-sys-title-small); margin: 8px 0 0; }
    @media (max-width: 600px) { .formulario { grid-template-columns: 1fr; } }
  `,
})
export class DialogoEmpresa {
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoEmpresa, { nombre: string; email: string; clave: string }>);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    nombreComercial: ['', Validators.required],
    nit: [''],
    razonSocial: [''],
    emailContacto: ['', Validators.email],
    telefonoContacto: [''],
    planCodigo: ['BASICO'],
    plantillaCodigo: ['REPUESTOS_AUTO'],
    nombreSucursal: ['Principal'],
    duenoNombre: ['', Validators.required],
    duenoEmail: ['', [Validators.required, Validators.email]],
    duenoPassword: [claveInicial(), [Validators.required, Validators.pattern(/^(?=.*[A-Za-z])(?=.*\d).{8,}$/)]],
  });

  protected generar(): void {
    this.form.controls.duenoPassword.setValue(claveInicial());
  }

  protected async crear(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const vacio = (t: string) => t.trim() || null;
    try {
      await firstValueFrom(
        this.http.post(api('/api/v1/admin/empresas'), {
          ...v,
          nombreComercial: v.nombreComercial.trim(),
          nit: vacio(v.nit),
          razonSocial: vacio(v.razonSocial),
          emailContacto: vacio(v.emailContacto),
          telefonoContacto: vacio(v.telefonoContacto),
          nombreSucursal: vacio(v.nombreSucursal),
          duenoNombre: v.duenoNombre.trim(),
          duenoEmail: v.duenoEmail.trim(),
        }),
      );
      this.ref.close({ nombre: v.duenoNombre.trim(), email: v.duenoEmail.trim(), clave: v.duenoPassword });
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}

/** Después de crear: el acceso del Dueño, para copiarlo y entregarlo. La contraseña no se vuelve a mostrar. */
@Component({
  selector: 'app-dialogo-acceso',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatIconModule],
  template: `
    <h2 mat-dialog-title>Empresa creada</h2>
    <mat-dialog-content>
      <p>Entréguele a <strong>{{ datos.nombre }}</strong> su acceso por un canal privado. La contraseña no se vuelve a mostrar.</p>
      <pre class="acceso">{{ texto }}</pre>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button (click)="copiar()"><mat-icon>content_copy</mat-icon> {{ copiado() ? 'Copiado' : 'Copiar' }}</button>
      <button mat-flat-button mat-dialog-close>Listo</button>
    </mat-dialog-actions>
  `,
  styles: `.acceso { background: var(--mat-sys-surface-container); padding: 12px; border-radius: 8px; white-space: pre-wrap; }`,
})
export class DialogoAcceso {
  protected readonly datos = inject<{ nombre: string; email: string; clave: string }>(MAT_DIALOG_DATA);
  private readonly portapapeles = inject(Clipboard);
  protected readonly copiado = signal(false);
  protected readonly texto = `Dirección: ${location.origin}\nCorreo: ${this.datos.email}\nContraseña: ${this.datos.clave}`;

  protected copiar(): void {
    this.copiado.set(this.portapapeles.copy(this.texto));
  }
}

const ESTADOS: Record<string, string> = { activo: 'Activa', suspendido: 'Suspendida', cancelado: 'Cancelada' };

/** RF-PLT-03, 13: empresas de la plataforma con su plan y consumo; suspender y reactivar. */
@Component({
  selector: 'app-empresas',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, DatePipe, MatButtonModule, MatButtonToggleModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Empresas</h1>
      <button mat-flat-button (click)="nueva()"><mat-icon>add_business</mat-icon> Empresa nueva</button>
    </div>
    <div class="fila-filtros">
      <mat-form-field class="buscar">
        <mat-label>Buscar por nombre o NIT</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput [formControl]="buscar" />
      </mat-form-field>
      <mat-button-toggle-group [value]="estado()" (change)="estado.set($event.value)" aria-label="Estado">
        <mat-button-toggle value="">Todas</mat-button-toggle>
        <mat-button-toggle value="activo">Activas</mat-button-toggle>
        <mat-button-toggle value="suspendido">Suspendidas</mat-button-toggle>
      </mat-button-toggle-group>
    </div>
    @if (empresas.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (empresas.error()) { <p class="negativo">{{ error(empresas.error()) }}</p> }
    @for (e of empresas.value() ?? []; track e.id) {
      <div class="empresa" [class.suspendida]="e.estado !== 'activo'">
        <div class="crece">
          <strong>{{ e.nombreComercial }}</strong> @if (e.nit) { <small>· NIT {{ e.nit }}</small> }
          <br /><small>{{ e.emailContacto ?? 'Sin correo' }} @if (e.telefonoContacto) { · {{ e.telefonoContacto }} } · desde {{ e.creadoEn | date: 'mediumDate' }}</small>
        </div>
        <div class="plan">Plan {{ e.plan }}</div>
        <div class="uso">
          <span [class.negativo]="e.maxUsuarios !== null && e.usuarios >= e.maxUsuarios">{{ e.usuarios }}@if (e.maxUsuarios !== null) {/{{ e.maxUsuarios }}} usuarios</span>
          <br /><span [class.negativo]="e.maxSucursales !== null && e.sucursalesActivas >= e.maxSucursales">{{ e.sucursalesActivas }}@if (e.maxSucursales !== null) {/{{ e.maxSucursales }}} sucursales</span>
        </div>
        <div class="estado" [class.negativo]="e.estado !== 'activo'">{{ estados[e.estado] }}</div>
        @if (e.estado === 'activo') {
          <button mat-stroked-button class="peligro" (click)="cambiar(e, 'suspender')">Suspender</button>
        } @else if (e.estado === 'suspendido') {
          <button mat-stroked-button (click)="cambiar(e, 'reactivar')">Reactivar</button>
        }
      </div>
    } @empty {
      @if (!empresas.isLoading()) { <p class="vacio">No hay empresas con este filtro.</p> }
    }
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .buscar { flex: 1 1 320px; max-width: 480px; }
    .empresa { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; padding: 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 8px; }
    .empresa.suspendida { background: color-mix(in srgb, var(--mat-sys-error-container) 30%, transparent); }
    .crece { flex: 1 1 260px; }
    .plan { min-width: 90px; }
    .uso { min-width: 120px; font: var(--mat-sys-body-small); }
    .estado { min-width: 90px; font-weight: 500; }
    .peligro { color: var(--mat-sys-error); }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Empresas {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS;
  protected readonly estado = signal('');
  protected readonly buscar = new FormControl('', { nonNullable: true });
  private readonly texto = toSignal(this.buscar.valueChanges.pipe(startWith(''), debounceTime(300), map(t => t.trim()), distinctUntilChanged()), {
    initialValue: '',
  });

  protected readonly empresas = rxResource({
    params: () => ({ buscar: this.texto(), estado: this.estado() }),
    stream: ({ params }) => {
      let p = new HttpParams();
      if (params.buscar) p = p.set('buscar', params.buscar);
      if (params.estado) p = p.set('estado', params.estado);
      return this.http.get<EmpresaAdmin[]>(api('/api/v1/admin/empresas'), { params: p });
    },
  });

  protected async nueva(): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open(DialogoEmpresa, { disableClose: true }).afterClosed());
    if (!r) return;
    this.empresas.reload();
    this.dialogo.open(DialogoAcceso, { data: r });
  }

  protected async cambiar(e: EmpresaAdmin, accion: 'suspender' | 'reactivar'): Promise<void> {
    if (accion === 'suspender') {
      const si = await firstValueFrom(
        this.dialogo
          .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
            data: {
              titulo: `Suspender ${e.nombreComercial}`,
              mensaje: 'Nadie de la empresa podrá entrar y se cierran sus sesiones abiertas. Sus datos se conservan y se puede reactivar.',
              boton: 'Suspender',
              peligro: true,
            },
          })
          .afterClosed(),
      );
      if (!si) return;
    }
    try {
      await firstValueFrom(this.http.post(api(`/api/v1/admin/empresas/${e.id}/${accion}`), {}));
      this.avisos.ok(accion === 'suspender' ? 'Empresa suspendida.' : 'Empresa reactivada.');
      this.empresas.reload();
    } catch (err) {
      this.avisos.error(err);
    }
  }
}
