import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { Categoria, Conteo } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { ESTADOS_CONTEO } from '../../core/textos';

/** Nuevo conteo: de todo el inventario, de una categoría o de una ubicación (RF-INV-06). */
@Component({
  selector: 'app-dialogo-conteo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>Nuevo conteo físico</h2>
    <mat-dialog-content>
      <p>Se toma la foto del stock de este momento; quien cuenta no ve cuánto dice el sistema.</p>
      <form [formGroup]="form" id="conteo" class="formulario" (ngSubmit)="crear()">
        <mat-form-field>
          <mat-label>Nombre</mat-label>
          <input matInput formControlName="nombre" maxlength="100" required />
        </mat-form-field>
        <mat-form-field>
          <mat-label>Qué contar</mat-label>
          <mat-select formControlName="alcance">
            <mat-option value="total">Todo el inventario</mat-option>
            <mat-option value="categoria">Una categoría</mat-option>
            <mat-option value="ubicacion">Una ubicación</mat-option>
          </mat-select>
        </mat-form-field>
        @if (valores().alcance === 'categoria') {
          <mat-form-field>
            <mat-label>Categoría</mat-label>
            <mat-select formControlName="categoriaId">
              @for (c of categorias.value() ?? []; track c.id) { <mat-option [value]="c.id">{{ c.nombre }}</mat-option> }
            </mat-select>
          </mat-form-field>
        }
        @if (valores().alcance === 'ubicacion') {
          <mat-form-field>
            <mat-label>Ubicación</mat-label>
            <input matInput formControlName="ubicacion" placeholder="Ej.: estante A" />
            <mat-hint>Entran las que empiezan así</mat-hint>
          </mat-form-field>
        }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="conteo" type="submit" [disabled]="!valido()">Crear conteo</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 12px; min-width: min(380px, 80vw); }`,
})
export class DialogoConteo {
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoConteo>);
  protected readonly categorias = consulta({ stream: () => this.http.get<Categoria[]>(api('/api/v1/categorias')) });
  protected readonly form = inject(FormBuilder).group({
    nombre: [`Conteo del ${new Date().toLocaleDateString('es-CO')}`, [Validators.required, Validators.pattern(/\S/)]],
    alcance: ['total', Validators.required],
    categoriaId: [null as string | null],
    ubicacion: [''],
  });
  protected readonly valores = toSignal(this.form.valueChanges, { initialValue: this.form.value });
  protected readonly valido = computed(() => {
    const v = this.valores();
    if (!v.nombre?.trim()) return false;
    return v.alcance === 'total' || (v.alcance === 'categoria' && !!v.categoriaId) || (v.alcance === 'ubicacion' && !!v.ubicacion?.trim());
  });

  protected crear(): void {
    if (!this.valido()) return;
    const v = this.form.getRawValue();
    this.ref.close({
      nombre: v.nombre!.trim(),
      alcance: v.alcance,
      categoriaId: v.alcance === 'categoria' ? v.categoriaId : null,
      ubicacion: v.alcance === 'ubicacion' ? v.ubicacion?.trim() : null,
    });
  }
}

/** RF-INV-06 a 08: conteos físicos. Quien cuenta ve solo los que tiene asignados. */
@Component({
  selector: 'app-conteos',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, MatButtonModule, MatCardModule, MatIconModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <h1 class="titulo-pagina">Conteos físicos</h1>
      @if (sesion.tiene('inventario.ajustar')) {
        <button mat-flat-button (click)="nuevo()"><mat-icon>add</mat-icon> Nuevo conteo</button>
      }
    </div>
    @if (conteos.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (conteos.error()) { <p class="negativo">{{ error(conteos.error()) }}</p> }
    @for (c of conteos.value() ?? []; track c.id) {
      <a class="conteo" [routerLink]="['/inventario/conteos', c.id]">
        <div class="crece">
          <strong>{{ c.numero }} · {{ c.nombre }}</strong>
          <br /><small>{{ c.creadoEn | date: 'medium' }} · {{ c.sucursalNombre }} @if (c.asignadoNombre) { · cuenta {{ c.asignadoNombre }} }</small>
        </div>
        <div>{{ c.contados }} de {{ c.productos }} contados @if (c.conDiferencia) { · <span class="negativo">{{ c.conDiferencia }} con diferencia</span> }</div>
        <div class="estado">{{ estados[c.estado] }}</div>
      </a>
    } @empty {
      @if (!conteos.isLoading()) { <p class="vacio">No hay conteos.</p> }
    }
  `,
  styles: `
    .encabezado { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; margin-bottom: 8px; }
    .conteo { display: flex; gap: 16px; align-items: center; flex-wrap: wrap; padding: 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 8px; color: inherit; text-decoration: none; }
    .conteo:hover { background: var(--mat-sys-surface-container-high); }
    .crece { flex: 1 1 260px; }
    .estado { font-weight: 500; min-width: 100px; text-align: right; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
  `,
})
export class Conteos {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  private readonly router = inject(Router);
  protected readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_CONTEO;

  protected readonly conteos = consulta({ stream: () => this.http.get<Conteo[]>(api('/api/v1/inventario/conteos')) });

  protected async nuevo(): Promise<void> {
    const datos = await firstValueFrom(this.dialogo.open(DialogoConteo).afterClosed());
    if (!datos) return;
    try {
      const c = await firstValueFrom(this.http.post<Conteo>(api('/api/v1/inventario/conteos'), datos));
      this.avisos.ok(`Conteo ${c.numero} creado con ${c.productos} productos.`);
      await this.router.navigate(['/inventario/conteos', c.id]);
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
