import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { descargar } from '../../core/descargas';
import { Importacion, Pagina } from '../../core/modelos';
import { ESTADOS_IMPORTACION } from '../../core/textos';
import { eliminarImportacion } from './eliminar';

/** RF-IMP-01 a 03: cargar el inventario desde un Excel. Primero se ve qué pasará; nada se guarda hasta confirmar. */
@Component({
  selector: 'app-importaciones',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, DatePipe, DecimalPipe, MatButtonModule, MatCardModule, MatIconModule, MatProgressBarModule],
  template: `
    <h1 class="titulo-pagina">Importar desde Excel</h1>
    <mat-card appearance="outlined" class="pasos">
      <mat-card-content>
        <ol>
          <li>
            Descargue la plantilla: trae las columnas de su tipo de negocio, instrucciones y ejemplos.
            También sirve su propio Excel si los encabezados se parecen (Referencia, Nombre, Precio…).
            <br /><button mat-stroked-button (click)="plantilla()"><mat-icon>download</mat-icon> Plantilla</button>
          </li>
          <li>
            Súbalo (hasta 10 MB y 20.000 filas). Todavía no se guarda nada: verá qué filas están listas, cuáles quedan pendientes, repetidas o con error.
            <br />
            <button mat-flat-button (click)="archivo.click()" [disabled]="subiendo()"><mat-icon>upload_file</mat-icon> {{ subiendo() ? 'Leyendo el archivo…' : 'Subir el Excel' }}</button>
            <input #archivo type="file" accept=".xlsx" hidden (change)="subir($event)" />
          </li>
          <li>Revise la vista previa y confirme.</li>
        </ol>
        @if (subiendo()) { <mat-progress-bar mode="indeterminate" /> }
      </mat-card-content>
    </mat-card>

    <h2 class="subtitulo">Importaciones anteriores</h2>
    @for (i of historial.value()?.items ?? []; track i.id) {
      <div class="importacion">
        <a class="datos" [routerLink]="['/importaciones', i.id]">
        <div class="crece"><strong>{{ i.nombreArchivo }}</strong><br /><small>{{ i.creadoEn | date: 'medium' }} · {{ i.totalFilas | number }} filas</small></div>
        <div>
          @if (i.estado === 'procesada') { {{ i.productosCreados | number }} creados · {{ i.productosActualizados | number }} actualizados }
          @else if (i.estado === 'procesando') { {{ i.filasProcesadas | number }} de {{ i.totalFilas | number }} filas guardadas }
          @else { {{ i.filasOk | number }} listas · {{ i.filasPendientes | number }} pendientes · {{ i.filasDuplicadas | number }} repetidas · {{ i.filasError | number }} con error }
        </div>
        <div class="estado">{{ estados[i.estado] }}</div>
        </a>
        <button mat-icon-button (click)="eliminar(i)" [disabled]="i.estado === 'procesando'" [attr.aria-label]="'Eliminar ' + i.nombreArchivo"><mat-icon>delete</mat-icon></button>
      </div>
    } @empty {
      @if (!historial.isLoading()) { <p class="vacio">Todavía no ha importado nada.</p> }
    }
  `,
  styles: `
    .pasos ol { margin: 0; padding-left: 20px; display: flex; flex-direction: column; gap: 16px; }
    .pasos button { margin-top: 8px; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .importacion { display: flex; gap: 8px; align-items: center; padding: 4px 8px 4px 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 8px; }
    .datos { flex: 1; min-width: 0; display: flex; gap: 16px; align-items: center; flex-wrap: wrap; padding: 8px 0; color: inherit; text-decoration: none; }
    .importacion:hover { background: var(--mat-sys-surface-container-high); }
    .crece { flex: 1 1 240px; overflow-wrap: anywhere; }
    .estado { min-width: 110px; margin-left: auto; text-align: right; font-weight: 500; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Importaciones {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly estados = ESTADOS_IMPORTACION;
  protected readonly subiendo = signal(false);

  protected readonly historial = consulta({
    stream: () => this.http.get<Pagina<Importacion>>(api('/api/v1/importaciones'), { params: new HttpParams().set('tamano', 20) }),
  });

  protected async plantilla(): Promise<void> {
    try {
      await descargar(this.http, '/api/v1/importaciones/plantilla', undefined, 'plantilla-inventario.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async subir(e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const archivo = input.files?.[0];
    input.value = '';
    if (!archivo) return;
    const datos = new FormData();
    datos.append('archivo', archivo);
    this.subiendo.set(true);
    try {
      const i = await firstValueFrom(this.http.post<Importacion>(api('/api/v1/importaciones'), datos));
      await this.router.navigate(['/importaciones', i.id]);
    } catch (err) {
      this.avisos.error(err);
    } finally {
      this.subiendo.set(false);
    }
  }

  protected async eliminar(i: Importacion): Promise<void> {
    try {
      const mensaje = await eliminarImportacion(this.dialogo, this.http, i);
      if (!mensaje) return;
      this.avisos.ok(mensaje);
      this.historial.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected readonly error = mensajeError;
}
