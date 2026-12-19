import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Pagina, Recepcion, RecepcionResumen } from '../../core/modelos';
import { ESTADOS_RECEPCION } from '../../core/textos';
import { SelectorProveedor } from '../../compartido/selector-proveedor';
import { PestanasCompras } from './pestanas';

/** RF-COM-08 a 12: subir la factura PDF del proveedor; el sistema la lee y deja la recepción en revisión. */
@Component({
  selector: 'app-dialogo-factura-pdf',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatIconModule, SelectorProveedor],
  template: `
    <h2 mat-dialog-title>Cargar factura PDF del proveedor</h2>
    <mat-dialog-content class="contenido">
      <p>Funciona con facturas electrónicas en PDF (con texto, no fotos). Antes de guardar se revisa cada línea.</p>
      <app-selector-proveedor [(valor)]="proveedorId" />
      <button mat-stroked-button type="button" (click)="archivo.click()"><mat-icon>attach_file</mat-icon> {{ nombre() ?? 'Elegir el PDF' }}</button>
      <input #archivo type="file" accept="application/pdf,.pdf" hidden (change)="elegir($event)" />
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button (click)="subir()" [disabled]="!proveedorId() || !pdf || subiendo()">{{ subiendo() ? 'Leyendo…' : 'Leer la factura' }}</button>
    </mat-dialog-actions>
  `,
  styles: `.contenido { display: flex; flex-direction: column; gap: 12px; min-width: min(420px, 80vw); }`,
})
export class DialogoFacturaPdf {
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoFacturaPdf, Recepcion>);
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly nombre = signal<string | null>(null);
  protected readonly subiendo = signal(false);
  protected readonly error = signal<string | null>(null);
  protected pdf: File | null = null;

  protected elegir(e: Event): void {
    this.pdf = (e.target as HTMLInputElement).files?.[0] ?? null;
    this.nombre.set(this.pdf?.name ?? null);
  }

  protected async subir(): Promise<void> {
    if (!this.pdf || !this.proveedorId()) return;
    this.subiendo.set(true);
    this.error.set(null);
    const datos = new FormData();
    datos.append('archivo', this.pdf);
    datos.append('proveedorId', this.proveedorId()!);
    try {
      this.ref.close(await firstValueFrom(this.http.post<Recepcion>(api('/api/v1/compras/recepciones/factura-pdf'), datos)));
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.subiendo.set(false);
    }
  }
}

/** Recepciones de mercancía con su fecha de pago. Las que están en revisión aún no cambian stock ni precios. */
@Component({
  selector: 'app-recepciones',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, MatButtonModule, MatFormFieldModule, MatIconModule, MatPaginatorModule, MatProgressBarModule,
    MatSelectModule, MatTableModule, PestanasCompras,
  ],
  template: `
    <h1 class="titulo-pagina">Compras</h1>
    <app-pestanas-compras />
    <div class="fila-filtros">
      <mat-form-field>
        <mat-label>Estado</mat-label>
        <mat-select [value]="estado()" (selectionChange)="estado.set($event.value); pagina.set(0)">
          <mat-option value="">Todas</mat-option>
          @for (e of estados; track e[0]) { <mat-option [value]="e[0]">{{ e[1] }}</mat-option> }
        </mat-select>
      </mat-form-field>
      <span class="crece"></span>
      <button mat-stroked-button (click)="cargarPdf()"><mat-icon>picture_as_pdf</mat-icon> Cargar factura PDF</button>
      <a mat-flat-button routerLink="/compras/recepciones/nueva"><mat-icon>add</mat-icon> Recepción sin orden</a>
    </div>
    @if (recepciones.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (recepciones.error()) { <p class="negativo">{{ error(recepciones.error()) }}</p> }
    <div class="tabla-ancha">
      <table mat-table [dataSource]="recepciones.value()?.items ?? []">
        <ng-container matColumnDef="fecha">
          <th mat-header-cell *matHeaderCellDef>Llegó</th>
          <td mat-cell *matCellDef="let r">{{ r.fecha | date: 'mediumDate' }}</td>
        </ng-container>
        <ng-container matColumnDef="proveedor">
          <th mat-header-cell *matHeaderCellDef>Proveedor</th>
          <td mat-cell *matCellDef="let r">{{ r.proveedorNombre }}</td>
        </ng-container>
        <ng-container matColumnDef="factura">
          <th mat-header-cell *matHeaderCellDef>Factura</th>
          <td mat-cell *matCellDef="let r">{{ r.numeroFacturaProveedor ?? '—' }} @if (r.ordenNumero) { <small>· orden {{ r.ordenNumero }}</small> } @if (r.origen === 'factura_pdf') { <small>· PDF</small> }</td>
        </ng-container>
        <ng-container matColumnDef="total">
          <th mat-header-cell *matHeaderCellDef class="numero">Total</th>
          <td mat-cell *matCellDef="let r" class="numero">{{ r.total | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
        </ng-container>
        <ng-container matColumnDef="pago">
          <th mat-header-cell *matHeaderCellDef>Se paga</th>
          <td mat-cell *matCellDef="let r">{{ r.fechaVencimientoPago ? (r.fechaVencimientoPago | date: 'mediumDate') : '—' }}</td>
        </ng-container>
        <ng-container matColumnDef="estado">
          <th mat-header-cell *matHeaderCellDef>Estado</th>
          <td mat-cell *matCellDef="let r" [class.pendiente]="r.estado === 'en_revision'">{{ textos[r.estado] }}</td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columnas"></tr>
        <tr mat-row *matRowDef="let fila; columns: columnas" class="fila" (click)="abrir(fila.id)"></tr>
        <tr class="mat-row" *matNoDataRow><td class="vacio" [attr.colspan]="columnas.length">No hay recepciones.</td></tr>
      </table>
    </div>
    <mat-paginator [length]="recepciones.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .crece { flex: 1; }
    .mat-column-fecha, .mat-column-total, .mat-column-pago { white-space: nowrap; }
    .pendiente { color: var(--mat-sys-tertiary); font-weight: 500; }
    small { color: var(--mat-sys-on-surface-variant); }
    .fila { cursor: pointer; }
    .fila:hover { background: var(--mat-sys-surface-container-high); }
    .vacio { padding: 24px; text-align: center; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Recepciones {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly textos = ESTADOS_RECEPCION;
  protected readonly estados = Object.entries(ESTADOS_RECEPCION);
  protected readonly columnas = ['fecha', 'proveedor', 'factura', 'total', 'pago', 'estado'];
  protected readonly estado = signal('');
  protected readonly pagina = signal(0);

  protected readonly recepciones = rxResource({
    params: () => ({ estado: this.estado(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 20);
      if (params.estado) p = p.set('estado', params.estado);
      return this.http.get<Pagina<RecepcionResumen>>(api('/api/v1/compras/recepciones'), { params: p });
    },
  });

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  protected abrir(id: string): void {
    void this.router.navigate(['/compras/recepciones', id]);
  }

  protected async cargarPdf(): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open<DialogoFacturaPdf, unknown, Recepcion>(DialogoFacturaPdf).afterClosed());
    if (!r) return;
    this.avisos.ok(`Factura leída: ${r.lineas.length} líneas. Revíselas antes de guardar.`);
    this.abrir(r.id);
  }
}
