import { Clipboard } from '@angular/cdk/clipboard';
import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Invitacion, Rol, Sucursal, Usuario } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';

interface DatosUsuario {
  usuario: Usuario | null;
  roles: Rol[];
  sucursales: Sucursal[];
}

/** Invitar o editar un usuario: rol, sucursales (ninguna = todas) y el tope de descuento del vendedor (RF-PLT-07, RF-VEN-03). */
@Component({
  selector: 'app-dialogo-usuario',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos.usuario ? 'Editar a ' + datos.usuario.nombre : 'Invitar un usuario' }}</h2>
    <mat-dialog-content>
      @if (!datos.usuario) { <p>Le llega un correo para crear su contraseña. El enlace vence en 72 horas.</p> }
      <form [formGroup]="form" id="usuario" class="formulario" (ngSubmit)="guardar()">
        <mat-form-field><mat-label>Nombre</mat-label><input matInput formControlName="nombre" required /></mat-form-field>
        @if (!datos.usuario) {
          <mat-form-field><mat-label>Correo</mat-label><input matInput type="email" formControlName="email" required /></mat-form-field>
        }
        <mat-form-field><mat-label>Teléfono (opcional)</mat-label><input matInput type="tel" formControlName="telefono" /></mat-form-field>
        <mat-form-field>
          <mat-label>Rol</mat-label>
          <mat-select formControlName="rol">
            @for (r of datos.roles; track r.codigo) { <mat-option [value]="r.codigo">{{ r.nombre }}</mat-option> }
          </mat-select>
          <mat-hint>{{ descripcionRol() }}</mat-hint>
        </mat-form-field>
        @if (datos.sucursales.length > 1) {
          <mat-form-field>
            <mat-label>Sucursales</mat-label>
            <mat-select formControlName="sucursales" multiple>
              @for (s of datos.sucursales; track s.id) { <mat-option [value]="s.id">{{ s.nombre }}</mat-option> }
            </mat-select>
            <mat-hint>Ninguna marcada = todas</mat-hint>
          </mat-form-field>
        }
        @if (form.value.rol === 'VENDEDOR') {
          <mat-form-field>
            <mat-label>Descuento máximo que puede dar (%)</mat-label>
            <input matInput type="number" min="0" max="100" formControlName="descuentoMaximoPct" />
          </mat-form-field>
        }
      </form>
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="usuario" type="submit" [disabled]="form.invalid || guardando()">{{ datos.usuario ? 'Guardar' : 'Invitar' }}</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; width: min(420px, 76vw); }`,
})
export class DialogoUsuario {
  protected readonly datos = inject<DatosUsuario>(MAT_DIALOG_DATA);
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoUsuario, Invitacion | Usuario>);
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly u = this.datos.usuario;
  protected readonly form = inject(FormBuilder).nonNullable.group({
    nombre: [this.u?.nombre ?? '', Validators.required],
    email: [this.u?.email ?? '', this.u ? [] : [Validators.required, Validators.email]],
    telefono: [this.u?.telefono ?? ''],
    rol: [this.u?.rol ?? 'VENDEDOR', Validators.required],
    sucursales: [this.u?.sucursales ?? ([] as string[])],
    descuentoMaximoPct: [this.u?.descuentoMaximoPct ?? 5, [Validators.min(0), Validators.max(100)]],
  });
  private readonly rolElegido = signal(this.form.controls.rol.value);
  protected readonly descripcionRol = computed(() => this.datos.roles.find(r => r.codigo === this.rolElegido())?.descripcion ?? '');

  constructor() {
    this.form.controls.rol.valueChanges.subscribe(v => this.rolElegido.set(v));
  }

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const base = { nombre: v.nombre.trim(), telefono: v.telefono.trim() || null, rol: v.rol, sucursales: v.sucursales };
    try {
      if (this.u) {
        let r = await firstValueFrom(this.http.put<Usuario>(api(`/api/v1/usuarios/${this.u.id}`), base));
        if (v.rol === 'VENDEDOR' && Number(v.descuentoMaximoPct) !== this.u.descuentoMaximoPct) {
          await firstValueFrom(this.http.put(api(`/api/v1/usuarios/${this.u.id}/descuento-maximo`), { porcentaje: Number(v.descuentoMaximoPct) }));
          r = { ...r, descuentoMaximoPct: Number(v.descuentoMaximoPct) };
        }
        this.ref.close(r);
      } else {
        const r = await firstValueFrom(
          this.http.post<Invitacion>(api('/api/v1/usuarios'), {
            ...base,
            email: v.email.trim(),
            descuentoMaximoPct: v.rol === 'VENDEDOR' ? Number(v.descuentoMaximoPct) : null,
          }),
        );
        this.ref.close(r);
      }
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}

/** Cuando el correo no está configurado, la API devuelve el enlace para entregarlo por WhatsApp u otro medio. */
@Component({
  selector: 'app-dialogo-enlace',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatIconModule],
  template: `
    <h2 mat-dialog-title>No se pudo enviar el correo</h2>
    <mat-dialog-content>
      <p>Entréguele este enlace a <strong>{{ datos.usuario.nombre }}</strong> por WhatsApp u otro medio. Sirve una sola vez y vence en 72 horas.</p>
      <p class="enlace">{{ datos.enlaceInvitacion }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button (click)="copiar()"><mat-icon>content_copy</mat-icon> {{ copiado() ? 'Copiado' : 'Copiar el enlace' }}</button>
      <button mat-flat-button mat-dialog-close>Listo</button>
    </mat-dialog-actions>
  `,
  styles: `.enlace { word-break: break-all; font-family: monospace; background: var(--mat-sys-surface-container); padding: 8px; border-radius: 8px; }`,
})
export class DialogoEnlace {
  protected readonly datos = inject<Invitacion>(MAT_DIALOG_DATA);
  private readonly portapapeles = inject(Clipboard);
  protected readonly copiado = signal(false);

  protected copiar(): void {
    this.copiado.set(this.portapapeles.copy(this.datos.enlaceInvitacion ?? ''));
  }
}

const ESTADOS: Record<string, string> = { invitado: 'Invitado (sin activar)', activo: 'Activo', bloqueado: 'Bloqueado' };

/** RF-PLT-07: usuarios de la empresa: invitar, cambiar rol y sucursales, bloquear y reenviar la invitación. */
@Component({
  selector: 'app-usuarios',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DecimalPipe, MatButtonModule, MatIconModule, MatMenuModule, MatProgressBarModule, MatTableModule],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Usuarios</h1>
      <button mat-flat-button (click)="editar(null)" [disabled]="!roles.value()"><mat-icon>person_add</mat-icon> Invitar usuario</button>
    </div>
    @if (usuarios.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (usuarios.error()) { <p class="negativo">{{ error(usuarios.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="usuarios.value() ?? []">
        <ng-container matColumnDef="nombre">
          <th mat-header-cell *matHeaderCellDef>Usuario</th>
          <td mat-cell *matCellDef="let u"><strong>{{ u.nombre }}</strong> @if (u.id === miId) { <small>(usted)</small> }<br /><small>{{ u.email }}</small></td>
        </ng-container>
        <ng-container matColumnDef="rol">
          <th mat-header-cell *matHeaderCellDef>Rol</th>
          <td mat-cell *matCellDef="let u">{{ u.rolNombre }} @if (u.rol === 'VENDEDOR') { <br /><small>descuento hasta {{ u.descuentoMaximoPct | number: '1.0-2' }}%</small> }</td>
        </ng-container>
        <ng-container matColumnDef="sucursales">
          <th mat-header-cell *matHeaderCellDef>Sucursales</th>
          <td mat-cell *matCellDef="let u">{{ nombresSucursales(u) }}</td>
        </ng-container>
        <ng-container matColumnDef="estado">
          <th mat-header-cell *matHeaderCellDef>Estado</th>
          <td mat-cell *matCellDef="let u" [class.negativo]="u.estado === 'bloqueado'">
            {{ estados[u.estado] }}
            @if (u.ultimoAcceso) { <br /><small>entró {{ u.ultimoAcceso | date: 'd MMM, h:mm a' }}</small> }
          </td>
        </ng-container>
        <ng-container matColumnDef="acciones">
          <th mat-header-cell *matHeaderCellDef></th>
          <td mat-cell *matCellDef="let u" class="numero">
            <button mat-icon-button [matMenuTriggerFor]="menu" aria-label="Opciones del usuario"><mat-icon>more_vert</mat-icon></button>
            <mat-menu #menu="matMenu">
              <button mat-menu-item (click)="editar(u)"><mat-icon>edit</mat-icon> Editar</button>
              @if (u.estado === 'invitado') {
                <button mat-menu-item (click)="reenviar(u)"><mat-icon>forward_to_inbox</mat-icon> Reenviar invitación</button>
              }
              @if (u.id !== miId) {
                @if (u.estado === 'bloqueado') {
                  <button mat-menu-item (click)="desbloquear(u)"><mat-icon>lock_open</mat-icon> Devolver el acceso</button>
                } @else {
                  <button mat-menu-item (click)="bloquear(u)"><mat-icon>block</mat-icon> Quitar el acceso</button>
                }
              }
            </mat-menu>
          </td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas"></tr>
      </table>
    </div>
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; margin-bottom: 8px; }
    small { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Usuarios {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly miId = inject(Sesion).usuario()?.id;
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS;
  protected readonly columnas = ['nombre', 'rol', 'sucursales', 'estado', 'acciones'];

  protected readonly usuarios = rxResource({ stream: () => this.http.get<Usuario[]>(api('/api/v1/usuarios')) });
  protected readonly roles = rxResource({ stream: () => this.http.get<Rol[]>(api('/api/v1/roles')) });
  protected readonly sucursales = rxResource({ stream: () => this.http.get<Sucursal[]>(api('/api/v1/sucursales')) });

  protected nombresSucursales(u: Usuario): string {
    if (u.sucursales.length === 0) return 'Todas';
    return (this.sucursales.value() ?? []).filter(s => u.sucursales.includes(s.id)).map(s => s.nombre).join(', ');
  }

  protected async editar(u: Usuario | null): Promise<void> {
    const r = await firstValueFrom(
      this.dialogo
        .open<DialogoUsuario, DatosUsuario, Invitacion | Usuario>(DialogoUsuario, {
          data: { usuario: u, roles: this.roles.value() ?? [], sucursales: (this.sucursales.value() ?? []).filter(s => s.activa) },
        })
        .afterClosed(),
    );
    if (!r) return;
    this.usuarios.reload();
    if ('correoEnviado' in r) this.mostrarInvitacion(r);
    else this.avisos.ok('Usuario actualizado.');
  }

  private mostrarInvitacion(r: Invitacion): void {
    if (r.correoEnviado) this.avisos.ok(`Invitación enviada a ${r.usuario.email}.`);
    else if (r.enlaceInvitacion) this.dialogo.open(DialogoEnlace, { data: r });
  }

  protected async reenviar(u: Usuario): Promise<void> {
    try {
      this.mostrarInvitacion(await firstValueFrom(this.http.post<Invitacion>(api(`/api/v1/usuarios/${u.id}/invitacion`), {})));
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async bloquear(u: Usuario): Promise<void> {
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: { titulo: `Quitar el acceso a ${u.nombre}`, mensaje: 'No podrá entrar y se cierran sus sesiones abiertas. Su historia se conserva y se le puede devolver el acceso.', boton: 'Quitar el acceso', peligro: true },
        })
        .afterClosed(),
    );
    if (!si) return;
    await this.cambiar(u, 'bloquear', 'Acceso quitado.');
  }

  protected async desbloquear(u: Usuario): Promise<void> {
    await this.cambiar(u, 'desbloquear', 'Acceso devuelto.');
  }

  private async cambiar(u: Usuario, accion: string, mensaje: string): Promise<void> {
    try {
      await firstValueFrom(this.http.post(api(`/api/v1/usuarios/${u.id}/${accion}`), {}));
      this.avisos.ok(mensaje);
      this.usuarios.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
