import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { Conteo } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { ESTADOS_CONTEO } from '../../core/textos';

/** RF-INV-07, 08: registrar lo contado (o con el Excel) y, quien aprueba, revisar las diferencias y ajustar. */
@Component({
  selector: 'app-detalle-conteo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, DatePipe, DecimalPipe, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/inventario/conteos" aria-label="Volver a los conteos"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Conteo {{ conteo.value()?.numero }}</h1>
    </div>
    @if (conteo.isLoading() && !conteo.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (conteo.error()) { <p class="negativo">{{ error(conteo.error()) }}</p> }

    @if (conteo.value(); as c) {
      <p class="resumen">
        {{ c.nombre }} · <strong>{{ estados[c.estado] }}</strong> · {{ c.contados }} de {{ c.productos }} contados
        @if (supervisa && c.conDiferencia) { · <span class="negativo">{{ c.conDiferencia }} con diferencia</span> }
        · creado {{ c.creadoEn | date: 'medium' }}
      </p>
      <div class="acciones">
        @if (c.estado === 'abierto') {
          <button mat-flat-button (click)="guardar(c)" [disabled]="cambios() === 0 || ocupado()"><mat-icon>save</mat-icon> Guardar {{ cambios() || '' }}</button>
          <button mat-stroked-button (click)="accion(c, 'terminar', 'Conteo enviado a revisión.')" [disabled]="cambios() > 0 || ocupado()"><mat-icon>done_all</mat-icon> Terminé de contar</button>
          <button mat-stroked-button (click)="excel(c)"><mat-icon>download</mat-icon> Lista en Excel</button>
          <button mat-stroked-button (click)="archivo.click()"><mat-icon>upload</mat-icon> Subir Excel lleno</button>
          <input #archivo type="file" accept=".xlsx" hidden (change)="subir(c, $event)" />
        }
        @if (supervisa && c.estado === 'en_revision') {
          <button mat-flat-button (click)="accion(c, 'aprobar', 'Diferencias aprobadas: el stock quedó ajustado.')" [disabled]="ocupado()"><mat-icon>check</mat-icon> Aprobar y ajustar el stock</button>
          <button mat-stroked-button (click)="accion(c, 'reabrir', 'Conteo devuelto para contar de nuevo.')" [disabled]="ocupado()"><mat-icon>replay</mat-icon> Contar de nuevo</button>
        }
        @if (supervisa && (c.estado === 'abierto' || c.estado === 'en_revision')) {
          <button mat-button class="peligro" (click)="accion(c, 'cancelar', 'Conteo cancelado.')" [disabled]="ocupado()">Cancelar el conteo</button>
        }
      </div>
      <mat-form-field class="filtro" subscriptSizing="dynamic">
        <mat-label>Buscar en el conteo</mat-label>
        <mat-icon matPrefix>search</mat-icon>
        <input matInput [formControl]="filtro" />
      </mat-form-field>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead>
            <tr>
              <th>Referencia</th><th>Producto</th><th>Ubicación</th>
              @if (supervisa) { <th class="numero">Sistema</th> }
              <th class="numero">Contado</th>
              @if (supervisa) { <th class="numero">Diferencia</th> }
            </tr>
          </thead>
          <tbody>
            @for (l of lineas(); track l.productoId) {
              <tr [class.diferencia]="supervisa && l.diferencia">
                <td>{{ l.referencia }}</td>
                <td>{{ l.nombre }}</td>
                <td>{{ l.ubicacion }}</td>
                @if (supervisa) { <td class="numero">{{ l.cantidadSistema | number: '1.0-2' }}</td> }
                <td class="numero">
                  @if (c.estado === 'abierto') {
                    <input class="celda" type="number" min="0" [value]="editado()[l.productoId] ?? l.cantidadContada ?? ''" (change)="cambiar(l.productoId, $event)" [attr.aria-label]="'Contado ' + l.referencia" />
                  } @else {
                    {{ l.cantidadContada !== null ? (l.cantidadContada | number: '1.0-2') : '—' }}
                  }
                </td>
                @if (supervisa) {
                  <td class="numero" [class.positivo]="(l.diferencia ?? 0) > 0" [class.negativo]="(l.diferencia ?? 0) < 0">
                    {{ l.diferencia !== null ? ((l.diferencia > 0 ? '+' : '') + (l.diferencia | number: '1.0-2')) : '' }}
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
      </div>
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .resumen { color: var(--mat-sys-on-surface-variant); }
    .acciones { display: flex; flex-wrap: wrap; gap: 8px; margin: 16px 0; }
    .peligro { color: var(--mat-sys-error); }
    .filtro { width: 100%; max-width: 420px; margin-bottom: 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; }
    .diferencia { background: color-mix(in srgb, var(--mat-sys-error-container) 40%, transparent); }
    .celda { width: 90px; text-align: right; padding: 6px; font: inherit; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; background: transparent; color: inherit; }
  `,
})
export class DetalleConteo {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  protected readonly supervisa = inject(Sesion).tiene('inventario.ajustar');
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_CONTEO;
  protected readonly ocupado = signal(false);
  /** Lo escrito y todavía no guardado, por producto. */
  protected readonly editado = signal<Record<string, number>>({});
  protected readonly cambios = computed(() => Object.keys(this.editado()).length);
  protected readonly filtro = new FormControl('', { nonNullable: true });
  private readonly textoFiltro = signal('');

  protected readonly conteo = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Conteo>(api(`/api/v1/inventario/conteos/${params}`)),
  });

  protected readonly lineas = computed(() => {
    const t = this.textoFiltro().trim().toLowerCase();
    const todas = this.conteo.value()?.lineas ?? [];
    return t ? todas.filter(l => `${l.referencia} ${l.nombre ?? ''} ${l.ubicacion ?? ''}`.toLowerCase().includes(t)) : todas;
  });

  constructor() {
    this.filtro.valueChanges.subscribe(v => this.textoFiltro.set(v));
  }

  protected cambiar(productoId: string, e: Event): void {
    const texto = (e.target as HTMLInputElement).value;
    if (texto === '') return;
    this.editado.update(x => ({ ...x, [productoId]: Math.max(0, Number(texto)) }));
  }

  protected async guardar(c: Conteo): Promise<void> {
    this.ocupado.set(true);
    try {
      const cuerpo = Object.entries(this.editado()).map(([productoId, cantidad]) => ({ productoId, cantidad }));
      this.conteo.set(await firstValueFrom(this.http.put<Conteo>(api(`/api/v1/inventario/conteos/${c.id}/cantidades`), cuerpo)));
      this.editado.set({});
      this.avisos.ok('Cantidades guardadas.');
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async accion(c: Conteo, accion: 'terminar' | 'aprobar' | 'reabrir' | 'cancelar', mensaje: string): Promise<void> {
    this.ocupado.set(true);
    try {
      this.conteo.set(await firstValueFrom(this.http.post<Conteo>(api(`/api/v1/inventario/conteos/${c.id}/${accion}`), {})));
      this.avisos.ok(mensaje);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async excel(c: Conteo): Promise<void> {
    try {
      await descargar(this.http, `/api/v1/inventario/conteos/${c.id}/excel`, undefined, `conteo-${c.numero}.xlsx`);
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async subir(c: Conteo, e: Event): Promise<void> {
    const input = e.target as HTMLInputElement;
    const archivo = input.files?.[0];
    input.value = '';
    if (!archivo) return;
    const datos = new FormData();
    datos.append('archivo', archivo);
    try {
      const r = await firstValueFrom(
        this.http.post<{ registradas: number; errores: string[] }>(api(`/api/v1/inventario/conteos/${c.id}/excel`), datos),
      );
      this.avisos.ok(`${r.registradas} cantidades registradas.${r.errores.length ? ' Errores: ' + r.errores.slice(0, 3).join('; ') : ''}`);
      this.conteo.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
