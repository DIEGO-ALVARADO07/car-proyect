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
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { Router } from '@angular/router';
import { debounceTime, distinctUntilChanged, firstValueFrom, map, startWith } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Pagina, Proveedor } from '../../core/modelos';

/** Crear o editar un proveedor. Los días de crédito fijan la fecha de pago de cada compra (RN-28). */
@Component({
  selector: 'app-dialogo-proveedor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos ? 'Editar proveedor' : 'Proveedor nuevo' }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="proveedor" class="formulario" (ngSubmit)="guardar()">
        <mat-form-field class="doble"><mat-label>Nombre</mat-label><input matInput formControlName="nombre" required /></mat-form-field>
        <mat-form-field><mat-label>Código o alias</mat-label><input matInput formControlName="codigo" maxlength="20" /></mat-form-field>
        <mat-form-field><mat-label>NIT</mat-label><input matInput formControlName="nit" /></mat-form-field>
        <mat-form-field><mat-label>Días de crédito</mat-label><input matInput type="number" min="0" formControlName="diasCredito" /><mat-hint>0 = de contado</mat-hint></mat-form-field>
        <mat-form-field><mat-label>Contacto</mat-label><input matInput formControlName="contactoNombre" /></mat-form-field>
        <mat-form-field><mat-label>Teléfono</mat-label><input matInput type="tel" formControlName="telefono" /></mat-form-field>
        <mat-form-field><mat-label>WhatsApp</mat-label><input matInput type="tel" formControlName="whatsapp" /></mat-form-field>
        <mat-form-field><mat-label>Correo</mat-label><input matInput type="email" formControlName="email" /></mat-form-field>
        <mat-form-field><mat-label>Dirección</mat-label><input matInput formControlName="direccion" /></mat-form-field>
        <mat-form-field><mat-label>Ciudad</mat-label><input matInput formControlName="ciudad" /></mat-form-field>
        <mat-form-field class="doble"><mat-label>Notas</mat-label><input matInput formControlName="notas" maxlength="500" /></mat-form-field>
      </form>
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="proveedor" type="submit" [disabled]="form.invalid || guardando()">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .formulario { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 4px 12px; padding-top: 8px; width: min(480px, 76vw); }
    .doble { grid-column: 1 / -1; }
    @media (max-width: 600px) { .formulario { grid-template-columns: 1fr; } }
  `,
})
export class DialogoProveedor {
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoProveedor, Proveedor>);
  protected readonly datos = inject<Proveedor | null>(MAT_DIALOG_DATA, { optional: true });
  protected readonly guardando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    nombre: [this.datos?.nombre ?? '', Validators.required],
    codigo: [this.datos?.codigo ?? ''],
    nit: [this.datos?.nit ?? ''],
    diasCredito: [this.datos?.diasCredito ?? 60, Validators.min(0)],
    contactoNombre: [this.datos?.contactoNombre ?? ''],
    telefono: [this.datos?.telefono ?? ''],
    whatsapp: [this.datos?.whatsapp ?? ''],
    email: [this.datos?.email ?? '', Validators.email],
    direccion: [this.datos?.direccion ?? ''],
    ciudad: [this.datos?.ciudad ?? ''],
    notas: [this.datos?.notas ?? ''],
  });

  protected async guardar(): Promise<void> {
    this.guardando.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const cuerpo = Object.fromEntries(
      Object.entries(v).map(([k, x]) => [k, typeof x === 'string' ? x.trim() || null : x]),
    );
    try {
      const p = this.datos
        ? await firstValueFrom(this.http.put<Proveedor>(api(`/api/v1/proveedores/${this.datos.id}`), cuerpo))
        : await firstValueFrom(this.http.post<Proveedor>(api('/api/v1/proveedores'), cuerpo));
      this.ref.close(p);
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.guardando.set(false);
    }
  }
}

/** Proveedores: buscar por nombre o código, crear, editar e inactivar (no se borran). */
@Component({
  selector: 'app-proveedores',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatButtonToggleModule, MatFormFieldModule, MatIconModule, MatInputModule, MatMenuModule,
    MatPaginatorModule, MatProgressBarModule, MatTableModule,
  ],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Proveedores</h1>
      <button mat-flat-button (click)="editar(null)"><mat-icon>add</mat-icon> Proveedor nuevo</button>
    </div>
    <div class="fila-filtros">
      <mat-form-field class="buscar">
        <mat-label>Buscar por nombre o código</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput [formControl]="buscar" />
      </mat-form-field>
      <mat-button-toggle-group [value]="activo()" (change)="activo.set($event.value); pagina.set(0)" aria-label="Estado">
        <mat-button-toggle [value]="true">Activos</mat-button-toggle>
        <mat-button-toggle [value]="false">Inactivos</mat-button-toggle>
      </mat-button-toggle-group>
    </div>
    @if (proveedores.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (proveedores.error()) { <p class="negativo">{{ error(proveedores.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="proveedores.value()?.items ?? []">
        <ng-container matColumnDef="nombre">
          <th mat-header-cell *matHeaderCellDef>Proveedor</th>
          <td mat-cell *matCellDef="let p"><strong>{{ p.nombre }}</strong> @if (p.codigo) { <small>({{ p.codigo }})</small> }<br /><small>{{ p.nit }}</small></td>
        </ng-container>
        <ng-container matColumnDef="contacto">
          <th mat-header-cell *matHeaderCellDef>Contacto</th>
          <td mat-cell *matCellDef="let p">{{ p.contactoNombre }}<br /><small>{{ p.telefono ?? p.whatsapp }}</small></td>
        </ng-container>
        <ng-container matColumnDef="credito">
          <th mat-header-cell *matHeaderCellDef class="numero">Crédito</th>
          <td mat-cell *matCellDef="let p" class="numero">{{ p.diasCredito ? p.diasCredito + ' días' : 'Contado' }}</td>
        </ng-container>
        <ng-container matColumnDef="acciones">
          <th mat-header-cell *matHeaderCellDef></th>
          <td mat-cell *matCellDef="let p" class="numero" (click)="$event.stopPropagation()">
            <button mat-icon-button [matMenuTriggerFor]="menu" aria-label="Opciones"><mat-icon>more_vert</mat-icon></button>
            <mat-menu #menu="matMenu">
              <button mat-menu-item (click)="editar(p)"><mat-icon>edit</mat-icon> Editar</button>
              <button mat-menu-item (click)="cambiarEstado(p)"><mat-icon>{{ p.activo ? 'block' : 'check_circle' }}</mat-icon> {{ p.activo ? 'Inactivar' : 'Reactivar' }}</button>
            </mat-menu>
          </td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay proveedores.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="proveedores.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .buscar { flex: 1 1 320px; max-width: 480px; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
  `,
})
export class Proveedores {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly columnas = ['nombre', 'contacto', 'credito', 'acciones'];
  protected readonly pagina = signal(0);
  protected readonly activo = signal(true);
  protected readonly buscar = new FormControl('', { nonNullable: true });
  private readonly texto = toSignal(this.buscar.valueChanges.pipe(startWith(''), debounceTime(300), map(t => t.trim()), distinctUntilChanged()), {
    initialValue: '',
  });

  constructor() {
    this.buscar.valueChanges.subscribe(() => this.pagina.set(0));
  }

  protected readonly proveedores = rxResource({
    params: () => ({ buscar: this.texto(), activo: this.activo(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 20).set('activo', params.activo);
      if (params.buscar) p = p.set('buscar', params.buscar);
      return this.http.get<Pagina<Proveedor>>(api('/api/v1/proveedores'), { params: p });
    },
  });

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected abrir(p: Proveedor): void {
    void this.router.navigate(['/proveedores', p.id]);
  }

  protected async editar(p: Proveedor | null): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open<DialogoProveedor, Proveedor | null, Proveedor>(DialogoProveedor, { data: p }).afterClosed());
    if (!r) return;
    this.avisos.ok(p ? 'Proveedor actualizado.' : 'Proveedor creado.');
    this.proveedores.reload();
  }

  protected async cambiarEstado(p: Proveedor): Promise<void> {
    try {
      await firstValueFrom(this.http.post(api(`/api/v1/proveedores/${p.id}/${p.activo ? 'inactivar' : 'activar'}`), {}));
      this.avisos.ok(p.activo ? 'Proveedor inactivado.' : 'Proveedor reactivado.');
      this.proveedores.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
