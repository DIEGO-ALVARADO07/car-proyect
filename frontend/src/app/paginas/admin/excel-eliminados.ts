import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { catchError, firstValueFrom, of } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { EmpresaAdmin, ImportacionEliminada, Pagina, ProductosRestaurados } from '../../core/modelos';
import { ESTADOS_IMPORTACION } from '../../core/textos';
import { productos } from '../importacion/eliminar';

/** RF-PLT-18: los Excel que eliminaron las empresas. Se pueden devolver durante 15 días; después se borran solos. */
@Component({
  selector: 'app-excel-eliminados',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DecimalPipe, MatButtonModule, MatFormFieldModule, MatIconModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule],
  template: `
    <h1 class="titulo-pagina">Excel eliminados</h1>
    <p class="ayuda">Archivos de importación que eliminaron las empresas. Al reactivar uno, la empresa recupera el archivo y los productos que se borraron con él. A los 15 días se borran solos.</p>
    <mat-form-field class="filtro">
      <mat-label>Empresa</mat-label>
      <mat-select [value]="empresa()" (selectionChange)="filtrar($event.value)">
        <mat-option value="">Todas</mat-option>
        @for (e of empresas.value() ?? []; track e.id) { <mat-option [value]="e.id">{{ e.nombreComercial }}</mat-option> }
      </mat-select>
    </mat-form-field>
    @if (eliminados.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (eliminados.error()) { <p class="negativo">{{ error(eliminados.error()) }}</p> }
    @for (i of eliminados.value()?.items ?? []; track i.id) {
      <div class="eliminado">
        <div class="crece">
          <strong>{{ i.nombreArchivo }}</strong><br />
          <small>{{ i.empresa }} · {{ i.totalFilas | number }} filas · {{ estados[i.estado] }}@if (i.productosCreados) { · {{ i.productosCreados | number }} creados }</small>
        </div>
        <div class="cuando"><small>Eliminado {{ i.eliminadaEn | date: 'medium' }}@if (i.eliminadaPor) { por {{ i.eliminadaPor }} }<br />Se borra el {{ i.seBorraEn | date: 'mediumDate' }}</small></div>
        <button mat-stroked-button (click)="reactivar(i)" [disabled]="ocupado() === i.id"><mat-icon>restore_from_trash</mat-icon> Reactivar</button>
      </div>
    } @empty {
      @if (!eliminados.isLoading() && !eliminados.error()) { <p class="ayuda">No hay archivos eliminados.</p> }
    }
    @if ((eliminados.value()?.total ?? 0) > 20) {
      <mat-paginator [length]="eliminados.value()!.total" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="pagina.set($event.pageIndex)" />
    }
  `,
  styles: `
    .ayuda, small { color: var(--mat-sys-on-surface-variant); }
    .filtro { width: min(360px, 100%); margin-bottom: 8px; }
    .eliminado { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; padding: 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 8px; }
    .crece { flex: 1 1 260px; overflow-wrap: anywhere; }
    .cuando { flex: 0 1 280px; }
  `,
})
export class ExcelEliminados {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_IMPORTACION;
  protected readonly empresa = signal('');
  protected readonly pagina = signal(0);
  protected readonly ocupado = signal<string | null>(null);

  protected readonly empresas = consulta({
    stream: () => this.http.get<EmpresaAdmin[]>(api('/api/v1/admin/empresas')).pipe(catchError(() => of([] as EmpresaAdmin[]))),
  });
  protected readonly eliminados = consulta({
    params: () => ({ empresa: this.empresa(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 20);
      if (params.empresa) p = p.set('empresaId', params.empresa);
      return this.http.get<Pagina<ImportacionEliminada>>(api('/api/v1/admin/importaciones-eliminadas'), { params: p });
    },
  });

  protected filtrar(empresa: string): void {
    this.empresa.set(empresa);
    this.pagina.set(0);
  }

  protected async reactivar(i: ImportacionEliminada): Promise<void> {
    this.ocupado.set(i.id);
    try {
      const r = await firstValueFrom(this.http.post<ProductosRestaurados>(api(`/api/v1/admin/importaciones-eliminadas/${i.id}/reactivar`), {}));
      this.avisos.ok(
        `${i.nombreArchivo} reactivado para ${i.empresa}` + (r.restaurados ? `, con ${productos(r.restaurados)}.` : '.')
          + (r.sinRestaurar ? ` ${r.sinRestaurar.toLocaleString('es-CO')} ${r.sinRestaurar === 1 ? 'no volvió' : 'no volvieron'}: su referencia ya la usa otro producto.` : ''),
      );
      this.eliminados.reload();
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(null);
    }
  }
}
