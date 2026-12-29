import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { EMPTY, catchError, exhaustMap, firstValueFrom, timer } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { descargar } from '../../core/descargas';
import { AccionDuplicado, FilaImportacion, Importacion, ImportacionDeshecha, Pagina, PlanDeshacer } from '../../core/modelos';
import { ESTADOS_IMPORTACION, RESULTADOS_FILA, USOS_PRODUCTO } from '../../core/textos';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';
import { eliminarImportacion } from './eliminar';

const ACCIONES: { valor: AccionDuplicado; texto: string }[] = [
  { valor: 'omitir', texto: 'No importar' },
  { valor: 'actualizar', texto: 'Actualizar el existente' },
  { valor: 'crear_nuevo', texto: 'Crear otro producto' },
];

/** "1 producto", "3.831 productos". */
function productos(n: number): string {
  return `${n.toLocaleString('es-CO')} ${n === 1 ? 'producto' : 'productos'}`;
}

/** RF-IMP-03 a 09, 14 y 15: vista previa, qué hacer con las repetidas, confirmar, reporte, deshacer y eliminar. */
@Component({
  selector: 'app-detalle-importacion',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatButtonToggleModule, MatCardModule, MatIconModule,
    MatPaginatorModule, MatProgressBarModule, MatSelectModule,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/importaciones" aria-label="Volver a las importaciones"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">{{ importacion.value()?.nombreArchivo }}</h1>
      @if (importacion.value(); as i) {
        <span class="crece"></span>
        <button mat-button class="peligro" (click)="eliminar(i)" [disabled]="ocupado() || i.estado === 'procesando'"><mat-icon>delete</mat-icon> Eliminar</button>
      }
    </div>
    @if (importacion.isLoading() && !importacion.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (importacion.error()) { <p class="negativo">{{ error(importacion.error()) }}</p> }

    @if (importacion.value(); as i) {
      <p class="resumen"><strong>{{ estados[i.estado] }}</strong> · {{ i.totalFilas | number }} filas · subido {{ i.creadoEn | date: 'medium' }}
        @if (i.procesadaEn) { · guardado {{ i.procesadaEn | date: 'medium' }} }</p>
      @if (i.estado === 'procesando') {
        <mat-progress-bar mode="determinate" [value]="(i.filasProcesadas / i.totalFilas) * 100" aria-label="Avance de la importación" />
        <p class="avance" role="status">
          Guardando: {{ i.filasProcesadas | number }} de {{ i.totalFilas | number }} filas.
          Puede salir de esta pantalla o cerrar la aplicación: la importación sigue sola.
        </p>
      }

      @if (i.estado === 'procesada') {
        <div class="tarjetas">
          <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Productos creados</div><div class="valor">{{ i.productosCreados | number }}</div></mat-card-content></mat-card>
          <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Actualizados</div><div class="valor">{{ i.productosActualizados | number }}</div></mat-card-content></mat-card>
          <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">No importadas</div><div class="valor">{{ i.filasOmitidas | number }}</div></mat-card-content></mat-card>
          <mat-card appearance="outlined"><mat-card-content><div class="etiqueta">Fallaron</div><div class="valor" [class.negativo]="i.filasFallidas > 0">{{ i.filasFallidas | number }}</div></mat-card-content></mat-card>
        </div>
        <div class="acciones">
          <a mat-flat-button routerLink="/productos/pendientes"><mat-icon>checklist</mat-icon> Completar los pendientes</a>
          <button mat-stroked-button (click)="reporte(i)"><mat-icon>download</mat-icon> Reporte de filas con problemas</button>
          @if (i.productosCreados > 0) {
            <button mat-stroked-button (click)="deshacer(i)" [disabled]="ocupado()"><mat-icon>undo</mat-icon> Deshacer la importación</button>
          }
        </div>
      } @else {
        <div class="tarjetas">
          @for (t of tarjetas(i); track t.resultado) {
            <mat-card appearance="outlined" class="tarjeta" [class.elegida]="filtro() === t.resultado" (click)="filtrar(t.resultado)">
              <mat-card-content>
                <div class="etiqueta">{{ t.texto }}</div>
                <div class="valor" [class.negativo]="t.resultado === 'error' && t.cantidad > 0">{{ t.cantidad | number }}</div>
                <small>{{ t.ayuda }}</small>
              </mat-card-content>
            </mat-card>
          }
        </div>
        @if (i.proveedoresNoEncontrados.length) {
          <p class="aviso">
            Proveedores que no existen: <strong>{{ i.proveedoresNoEncontrados.join(', ') }}</strong>. Créelos en
            <a routerLink="/proveedores">Proveedores</a> y pulse <strong>Validar de nuevo</strong>, o se importan sin proveedor.
          </p>
        }
        <p class="columnas">Columnas reconocidas: {{ columnas(i) || 'ninguna' }}</p>
        @if (i.estado === 'vista_previa') {
          <div class="acciones">
            @if (i.filasDuplicadas > 0) {
              <span>Repetidas:</span>
              @for (a of acciones; track a.valor) {
                <button mat-stroked-button (click)="duplicados(i, a.valor, null)">{{ a.texto }} (todas)</button>
              }
            }
            <span class="crece"></span>
            <button mat-button class="peligro" (click)="cancelar(i)" [disabled]="ocupado()">Descartar</button>
            <button mat-stroked-button (click)="revalidar(i)" [disabled]="ocupado()"><mat-icon>refresh</mat-icon> Validar de nuevo</button>
            <button mat-flat-button (click)="confirmar(i)" [disabled]="ocupado() || i.filasOk + i.filasPendientes + i.filasDuplicadas === 0">
              <mat-icon>check</mat-icon> Confirmar e importar
            </button>
          </div>
        }
      }

      <h2 class="subtitulo">
        Filas @if (filtro()) { · {{ resultados[filtro()!] }} <button mat-button (click)="filtrar(null)">Ver todas</button> }
      </h2>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>Fila</th><th>Resultado</th><th>Referencia</th><th>Nombre</th><th>Categoría</th><th class="numero">Precio</th><th class="numero">Cantidad</th><th>Observaciones</th></tr></thead>
          <tbody>
            @for (f of filas.value()?.items ?? []; track f.id) {
              <tr [class]="f.resultado">
                <td>{{ f.numeroFila }}</td>
                <td class="resultado">
                  {{ resultados[f.resultado] }}
                  @if (f.resultado === 'duplicada' && !f.procesada && i.estado === 'vista_previa') {
                    <mat-select class="accion" [value]="f.accionDuplicado" (selectionChange)="duplicados(i, $event.value, f.numeroFila)" aria-label="Qué hacer con la fila repetida" placeholder="Decidir">
                      @for (a of acciones; track a.valor) { <mat-option [value]="a.valor">{{ a.texto }}</mat-option> }
                    </mat-select>
                  }
                  @if (f.estadoProducto) { <br /><small>{{ f.estadoProducto }}</small> }
                </td>
                <td>
                  @if (f.productoId) { <a [routerLink]="['/productos', f.productoId]">{{ f.datos.referencia }}</a> } @else { {{ f.datos.referencia }} }
                  @if (f.datos.referenciaGenerada) { <br /><small>generada</small> }
                </td>
                <td>{{ f.datos.nombre }}</td>
                <td>{{ f.datos.categoria }}</td>
                <td class="numero">{{ f.datos.precioVenta !== null ? (f.datos.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '' }}</td>
                <td class="numero">{{ f.datos.cantidad !== null ? (f.datos.cantidad | number: '1.0-2') : '' }}</td>
                <td class="observaciones">{{ f.observaciones.join(' · ') }} @if (f.errorProceso) { <span class="negativo">{{ f.errorProceso }}</span> }</td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="vacio">No hay filas{{ filtro() ? ' de este tipo' : '' }}.</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="filas.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="50" [hidePageSize]="true" (page)="paginar($event)" />
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; word-break: break-all; }
    .resumen, .columnas, .avance { color: var(--mat-sys-on-surface-variant); }
    .tarjeta { cursor: pointer; }
    .tarjeta.elegida { outline: 2px solid var(--mat-sys-primary); }
    .aviso { padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); }
    .acciones { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; margin: 16px 0; }
    .crece { flex: 1; }
    .peligro { color: var(--mat-sys-error); }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; display: flex; align-items: center; gap: 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; vertical-align: top; }
    .tabla .numero { text-align: right; white-space: nowrap; }
    tr.error td { background: color-mix(in srgb, var(--mat-sys-error-container) 35%, transparent); }
    tr.duplicada td { background: color-mix(in srgb, var(--mat-sys-tertiary-container) 35%, transparent); }
    .resultado { min-width: 110px; }
    .accion { display: block; width: 170px; margin-top: 4px; font-size: 13px; }
    .observaciones { font-size: 13px; color: var(--mat-sys-on-surface-variant); min-width: 200px; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 16px; }
  `,
})
export class DetalleImportacion {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_IMPORTACION;
  protected readonly resultados = RESULTADOS_FILA;
  protected readonly acciones = ACCIONES;
  protected readonly ocupado = signal(false);
  protected readonly filtro = signal<string | null>(null);
  protected readonly pagina = signal(0);

  protected readonly importacion = consulta({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Importacion>(api(`/api/v1/importaciones/${params}`)),
  });
  protected readonly filas = consulta({
    params: () => ({ id: this.id(), resultado: this.filtro(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 50);
      if (params.resultado) p = p.set('resultado', params.resultado);
      return this.http.get<Pagina<FilaImportacion>>(api(`/api/v1/importaciones/${params.id}/filas`), { params: p });
    },
  });

  constructor() {
    // El servidor guarda en segundo plano: mientras tanto se consulta el avance cada 2 segundos. Si una
    // consulta falla (la red se cayó un momento) no se borra lo que hay en pantalla: se intenta en la siguiente.
    const guardando = computed(() => this.importacion.value()?.estado === 'procesando');
    effect(alSalir => {
      if (!guardando()) return;
      const ruta = api(`/api/v1/importaciones/${this.id()}`);
      const avance = timer(2000, 2000)
        .pipe(exhaustMap(() => this.http.get<Importacion>(ruta).pipe(catchError(() => EMPTY))))
        .subscribe(i => {
          this.importacion.set(i);
          if (i.estado === 'procesando') return;
          this.filas.reload();
          this.avisos.ok('Importación guardada.');
        });
      alSalir(() => avance.unsubscribe());
    });
  }

  protected tarjetas(i: Importacion) {
    return [
      { resultado: 'ok', texto: 'Listas', cantidad: i.filasOk, ayuda: 'Quedan activas para vender' },
      { resultado: 'pendiente', texto: 'Pendientes', cantidad: i.filasPendientes, ayuda: 'Se crean; falta completar datos' },
      { resultado: 'duplicada', texto: 'Repetidas', cantidad: i.filasDuplicadas, ayuda: 'La referencia ya existe' },
      { resultado: 'error', texto: 'Con error', cantidad: i.filasError, ayuda: 'No se importan' },
    ];
  }

  protected columnas(i: Importacion): string {
    return i.columnasReconocidas.map(c => c.replace(/_/g, ' ')).join(', ');
  }

  protected filtrar(resultado: string | null): void {
    this.filtro.set(this.filtro() === resultado ? null : resultado);
    this.pagina.set(0);
  }

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }

  private async hacer(accion: () => Promise<Importacion | unknown>, mensaje?: string): Promise<void> {
    this.ocupado.set(true);
    try {
      const r = await accion();
      if (r && typeof r === 'object' && 'estado' in r) this.importacion.set(r as Importacion);
      else this.importacion.reload();
      this.filas.reload();
      if (mensaje) this.avisos.ok(mensaje);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected duplicados(i: Importacion, accion: AccionDuplicado, fila: number | null): Promise<void> {
    return this.hacer(
      () => firstValueFrom(this.http.put(api(`/api/v1/importaciones/${i.id}/duplicados`), { accion, filas: fila === null ? null : [fila] })),
      fila === null ? 'Decisión aplicada a todas las repetidas.' : undefined,
    );
  }

  protected revalidar(i: Importacion): Promise<void> {
    return this.hacer(() => firstValueFrom(this.http.post<Importacion>(api(`/api/v1/importaciones/${i.id}/revalidar`), {})), 'Validado de nuevo.');
  }

  protected async confirmar(i: Importacion): Promise<void> {
    const sinDecidir = i.filasDuplicadas > 0 ? ' Las repetidas sin decidir no se importan.' : '';
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: {
            titulo: 'Confirmar la importación',
            mensaje: `Se crean o actualizan los productos y las cantidades entran al inventario como carga inicial. Las filas con error no se importan.${sinDecidir}`,
            boton: 'Importar',
          },
        })
        .afterClosed(),
    );
    if (!si) return;
    await this.hacer(() => firstValueFrom(this.http.post<Importacion>(api(`/api/v1/importaciones/${i.id}/confirmar`), {})));
  }

  protected async cancelar(i: Importacion): Promise<void> {
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: { titulo: 'Descartar la importación', mensaje: 'No se guarda nada de este archivo.', boton: 'Descartar', peligro: true },
        })
        .afterClosed(),
    );
    if (!si) return;
    await this.hacer(() => firstValueFrom(this.http.post(api(`/api/v1/importaciones/${i.id}/cancelar`), {})), 'Importación descartada.');
    await this.router.navigate(['/importaciones']);
  }

  protected async deshacer(i: Importacion): Promise<void> {
    this.ocupado.set(true);
    try {
      const ruta = api(`/api/v1/importaciones/${i.id}/deshacer`);
      const plan = await firstValueFrom(this.http.get<PlanDeshacer>(ruta));
      if (!(await this.confirmarDeshacer(plan))) return;
      const r = await firstValueFrom(this.http.post<ImportacionDeshecha>(ruta, {}));
      this.importacion.set(r.importacion);
      this.filtrar(null);
      this.filas.reload();
      this.avisos.ok(`Importación deshecha: ${productos(r.retirados)} fuera del catálogo` + (r.conservados ? ` y ${r.conservados.toLocaleString('es-CO')} en uso que se conservan.` : '.'));
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  private async confirmarDeshacer(plan: PlanDeshacer): Promise<boolean> {
    const nada = plan.retirar === 0;
    const mensaje = nada
      ? 'No hay nada que retirar: todos los productos que creó esta importación ya están en uso.'
      : [
          `Se ${plan.retirar === 1 ? 'borra' : 'borran'} del catálogo ${productos(plan.retirar)} que nadie ha usado, con sus cantidades. El archivo vuelve a quedar sin confirmar, por si quiere importarlo otra vez.`,
          plan.editados ? `Alguien cambió a mano ${plan.editados.toLocaleString('es-CO')} de ellos después de importar: esos cambios se pierden.` : '',
          plan.actualizados
            ? `Además actualizó ${productos(plan.actualizados)} que ya ${plan.actualizados === 1 ? 'existía: se queda' : 'existían: se quedan'} con los datos del archivo.`
            : '',
        ].filter(Boolean).join(' ');
    const renglones = plan.conservados.map(c => `${c.referencia}${c.nombre ? ` · ${c.nombre}` : ''}: ${USOS_PRODUCTO[c.motivo] ?? 'está en uso'}`);
    if (plan.conservar > renglones.length) renglones.push(`y ${(plan.conservar - renglones.length).toLocaleString('es-CO')} más`);
    const si = await firstValueFrom(
      this.dialogo
        .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
          data: {
            titulo: 'Deshacer la importación',
            mensaje,
            lista: plan.conservar ? { titulo: `Se ${plan.conservar === 1 ? 'conserva' : 'conservan'} ${productos(plan.conservar)}:`, renglones } : undefined,
            boton: nada ? 'Entendido' : 'Deshacer',
            peligro: !nada,
          },
        })
        .afterClosed(),
    );
    return si === true && !nada;
  }

  protected async eliminar(i: Importacion): Promise<void> {
    this.ocupado.set(true);
    try {
      if (!(await eliminarImportacion(this.dialogo, this.http, i))) return;
      this.avisos.ok('Archivo eliminado.');
      await this.router.navigate(['/importaciones']);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async reporte(i: Importacion): Promise<void> {
    try {
      await descargar(this.http, `/api/v1/importaciones/${i.id}/reporte`, undefined, 'reporte-importacion.xlsx');
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
