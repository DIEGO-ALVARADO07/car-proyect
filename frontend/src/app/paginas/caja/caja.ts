import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, codigoError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { SesionCaja } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { metodoPago, tipoMovimiento } from '../../core/textos';
import { DialogoCierre, DialogoMovimiento, ResultadoCierre, ResultadoMovimiento } from './dialogos';

/** RF-CAJ-01 a 03: mi caja del día: abrirla, ver el libro, retiros e ingresos y cerrarla con arqueo. */
@Component({
  selector: 'app-caja',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule,
    MatInputModule, MatTableModule, MatProgressBarModule,
  ],
  template: `
    <div class="titulo">
      <h1 class="titulo-pagina">Mi caja</h1>
      <a mat-stroked-button routerLink="/caja/historial"><mat-icon>history</mat-icon> {{ supervisa ? 'Historial de cajas' : 'Mis cajas anteriores' }}</a>
    </div>
    @if (cargando()) { <mat-progress-bar mode="indeterminate" /> }

    @if (cerrada(); as c) {
      <mat-card appearance="outlined" class="aviso">
        <mat-card-content>
          <p><strong>Caja cerrada.</strong> Efectivo contado {{ c.efectivoContado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}
            @if (c.diferencia) {
              — <span [class.negativo]="c.diferencia < 0" [class.positivo]="c.diferencia > 0">
                {{ c.diferencia < 0 ? 'faltante' : 'sobrante' }} de {{ (c.diferencia < 0 ? -c.diferencia : c.diferencia) | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}
              </span>
            } @else { — sin diferencias. }
          </p>
        </mat-card-content>
      </mat-card>
    }

    @if (!sesion() && !cargando()) {
      <mat-card appearance="outlined" class="abrir">
        <mat-card-content>
          <p>No tiene una caja abierta. Cuente el efectivo con el que empieza (la base) y abra la caja.</p>
          <div class="fila-filtros">
            <mat-form-field>
              <mat-label>Base inicial</mat-label>
              <input matInput type="number" min="0" [formControl]="base" />
            </mat-form-field>
            <button mat-flat-button (click)="abrir()" [disabled]="base.invalid || guardando()"><mat-icon>lock_open</mat-icon> Abrir caja</button>
          </div>
        </mat-card-content>
      </mat-card>
    }

    @if (sesion(); as s) {
      <div class="fila-filtros acciones">
        <a mat-flat-button routerLink="/ventas/nueva"><mat-icon>point_of_sale</mat-icon> Nueva venta</a>
        <button mat-stroked-button (click)="movimiento('retiro')"><mat-icon>remove</mat-icon> Retiro</button>
        <button mat-stroked-button (click)="movimiento('ingreso_otro')"><mat-icon>add</mat-icon> Otro ingreso</button>
        <span class="espacio"></span>
        <button mat-stroked-button color="warn" (click)="cerrar()"><mat-icon>lock</mat-icon> Cerrar caja</button>
      </div>

      <div class="tarjetas">
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Abierta</div>
          <div class="valor">{{ s.abiertaEn | date: 'shortTime' }}</div>
          <small>{{ s.abiertaEn | date: 'EEEE d MMM' }}</small><br />
          <small>{{ s.cajaNombre }}</small>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Base inicial</div>
          <div class="valor">{{ s.montoApertura | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Efectivo esperado</div>
          <div class="valor">{{ s.efectivoEsperado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
        </mat-card-content></mat-card>
        @for (m of otrosMetodos(); track m.metodoPago) {
          <mat-card appearance="outlined"><mat-card-content>
            <div class="etiqueta">{{ texto(m.metodoPago) }}</div>
            <div class="valor">{{ m.neto | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
          </mat-card-content></mat-card>
        }
      </div>

      <h2 class="subtitulo">Libro de la caja</h2>
      <div class="tabla-ancha">
        <table mat-table [dataSource]="s.movimientos">
          <ng-container matColumnDef="hora">
            <th mat-header-cell *matHeaderCellDef>Fecha</th>
            <td mat-cell *matCellDef="let m">{{ m.fecha | date: 'd MMM, h:mm a' }}</td>
          </ng-container>
          <ng-container matColumnDef="tipo">
            <th mat-header-cell *matHeaderCellDef>Movimiento</th>
            <td mat-cell *matCellDef="let m">{{ tipo(m.tipo) }}</td>
          </ng-container>
          <ng-container matColumnDef="detalle">
            <th mat-header-cell *matHeaderCellDef>Detalle</th>
            <td mat-cell *matCellDef="let m">{{ m.descripcion }}</td>
          </ng-container>
          <ng-container matColumnDef="metodo">
            <th mat-header-cell *matHeaderCellDef>Método</th>
            <td mat-cell *matCellDef="let m">{{ texto(m.metodoPago) }}</td>
          </ng-container>
          <ng-container matColumnDef="valor">
            <th mat-header-cell *matHeaderCellDef class="numero">Valor</th>
            <td mat-cell *matCellDef="let m" class="numero" [class.negativo]="m.valor < 0">{{ m.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columnas"></tr>
          <tr mat-row *matRowDef="let fila; columns: columnas"></tr>
          <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">Todavía no hay movimientos.</td></tr>
        </table>
      </div>
    }
  `,
  styles: `
    .abrir, .aviso { margin-bottom: 16px; }
    .titulo { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; }
    .acciones .espacio { flex: 1; }
    .mat-column-hora, .mat-column-valor { white-space: nowrap; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 8px 0; }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Caja {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly supervisa = inject(Sesion).tiene('caja.supervisar');

  protected readonly sesion = signal<SesionCaja | null>(null);
  protected readonly cerrada = signal<SesionCaja | null>(null);
  protected readonly cargando = signal(true);
  protected readonly guardando = signal(false);
  protected readonly base = new FormControl(0, { nonNullable: true, validators: [Validators.required, Validators.min(0)] });
  protected readonly columnas = ['hora', 'tipo', 'detalle', 'metodo', 'valor'];
  protected readonly texto = metodoPago;
  protected readonly tipo = tipoMovimiento;
  protected readonly otrosMetodos = computed(() => (this.sesion()?.porMetodo ?? []).filter(m => m.metodoPago !== 'efectivo'));

  constructor() {
    void this.cargar();
  }

  private async cargar(): Promise<void> {
    this.cargando.set(true);
    try {
      this.sesion.set(await firstValueFrom(this.http.get<SesionCaja>(api('/api/v1/caja/sesiones/actual'))));
    } catch (e) {
      // Sin caja abierta: se muestra el formulario para abrirla.
      if (!(e instanceof HttpErrorResponse && codigoError(e) === 'caja.sin_sesion')) this.avisos.error(e);
      this.sesion.set(null);
    } finally {
      this.cargando.set(false);
    }
  }

  protected async abrir(): Promise<void> {
    this.guardando.set(true);
    try {
      this.sesion.set(await firstValueFrom(this.http.post<SesionCaja>(api('/api/v1/caja/sesiones'), { montoApertura: this.base.value })));
      this.cerrada.set(null);
      this.avisos.ok('Caja abierta.');
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.guardando.set(false);
    }
  }

  protected async movimiento(tipo: 'retiro' | 'ingreso_otro'): Promise<void> {
    const resultado = await firstValueFrom(
      this.dialogo.open<DialogoMovimiento, unknown, ResultadoMovimiento>(DialogoMovimiento, { data: { tipo } }).afterClosed(),
    );
    const s = this.sesion();
    if (!resultado || !s) return;
    try {
      this.sesion.set(await firstValueFrom(this.http.post<SesionCaja>(api(`/api/v1/caja/sesiones/${s.id}/movimientos`), resultado)));
      this.avisos.ok(tipo === 'retiro' ? 'Retiro registrado.' : 'Ingreso registrado.');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async cerrar(): Promise<void> {
    const s = this.sesion();
    if (!s) return;
    const resultado = await firstValueFrom(
      this.dialogo.open<DialogoCierre, unknown, ResultadoCierre>(DialogoCierre, { data: { efectivoEsperado: s.efectivoEsperado } }).afterClosed(),
    );
    if (!resultado) return;
    try {
      const cerrada = await firstValueFrom(this.http.post<SesionCaja>(api(`/api/v1/caja/sesiones/${s.id}/cerrar`), resultado));
      this.cerrada.set(cerrada);
      this.sesion.set(null);
      this.avisos.ok('Caja cerrada.');
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
