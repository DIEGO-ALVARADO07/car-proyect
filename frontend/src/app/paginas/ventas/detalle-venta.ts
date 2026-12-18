import { CurrencyPipe, DatePipe, DecimalPipe, UpperCasePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Devolucion, Venta } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { FACTURACION, metodoPago } from '../../core/textos';
import { DatosDevolucion, DatosTexto, DialogoDevolucion, DialogoTexto, ResultadoDevolucion } from './dialogos-venta';

/** RF-VEN-10 a 13: detalle de la venta (lo necesario para facturar a mano), anulación, devoluciones y n.º de factura. */
@Component({
  selector: 'app-detalle-venta',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    RouterLink, CurrencyPipe, DatePipe, DecimalPipe, UpperCasePipe, MatButtonModule, MatCardModule, MatIconModule,
    MatProgressBarModule,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/ventas" aria-label="Volver a las ventas"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Venta {{ venta.value()?.numero }}</h1>
    </div>
    @if (venta.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (venta.error()) { <p class="negativo">{{ error(venta.error()) }}</p> }

    @if (venta.value(); as v) {
      <div class="acciones no-imprimir">
        <a mat-flat-button routerLink="/ventas/nueva"><mat-icon>add</mat-icon> Otra venta</a>
        <button mat-stroked-button (click)="imprimir()"><mat-icon>print</mat-icon> Imprimir</button>
        @if (v.estado === 'registrada' && sesion.tiene('ventas.facturacion') && v.estadoFacturacion === 'por_facturar') {
          <button mat-stroked-button (click)="facturar(v)"><mat-icon>receipt_long</mat-icon> Registrar factura</button>
        }
        @if (v.estado === 'registrada' && sesion.tiene('ventas.anular')) {
          <button mat-stroked-button (click)="devolver(v)" [disabled]="!quedaPorDevolver()"><mat-icon>undo</mat-icon> Devolución</button>
          <button mat-stroked-button class="peligro" (click)="anular(v)" [disabled]="(devoluciones.value() ?? []).length > 0"><mat-icon>block</mat-icon> Anular</button>
        }
      </div>

      <mat-card appearance="outlined">
        <mat-card-content>
          <div class="datos">
            <div><span class="etiqueta">Fecha</span>{{ v.fecha | date: 'medium' }}</div>
            <div><span class="etiqueta">Tipo</span>{{ v.tipo === 'credito' ? 'Crédito' : 'Contado' }}</div>
            <div><span class="etiqueta">Vendedor</span>{{ v.vendedorNombre }}</div>
            <div><span class="etiqueta">Sucursal</span>{{ v.sucursalNombre }}</div>
            <div><span class="etiqueta">Cliente</span>
              @if (v.cliente; as c) { {{ c.nombre }} · {{ c.tipoDocumento | uppercase }} {{ c.numeroDocumento }} } @else { Consumidor final }
            </div>
            <div><span class="etiqueta">Factura</span>
              @if (v.estado === 'anulada' && !v.numeroFacturaExterna) { No aplica } @else {
                {{ facturacion[v.estadoFacturacion] }} @if (v.numeroFacturaExterna) { · n.º {{ v.numeroFacturaExterna }} }
              }
            </div>
          </div>
          @if (v.estado === 'anulada') {
            <p class="anulada"><mat-icon>block</mat-icon> <strong>Venta anulada.</strong> Motivo: {{ v.motivoAnulacion }}</p>
          }

          <div class="tabla-ancha">
            <table class="lineas">
              <thead><tr><th>Referencia</th><th>Descripción</th><th class="numero">Cant.</th><th class="numero">Precio</th><th class="numero">Desc.</th><th class="numero">Subtotal</th></tr></thead>
              <tbody>
                @for (l of v.lineas; track l.id) {
                  <tr>
                    <td>{{ l.referencia }}</td><td>{{ l.descripcion }}</td>
                    <td class="numero">{{ l.cantidad | number: '1.0-2' }}</td>
                    <td class="numero">{{ l.precioUnitario | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                    <td class="numero">{{ l.descuento | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                    <td class="numero">{{ l.subtotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>

          <div class="pie">
            <div>
              <span class="etiqueta">Pagos</span>
              @for (p of v.pagos; track $index) {
                <div>{{ metodo(p.metodoPago) }}: {{ p.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} @if (p.referencia) { ({{ p.referencia }}) }</div>
              } @empty {
                <div>{{ v.tipo === 'credito' ? 'Sin cuota inicial' : '—' }}</div>
              }
              @if (v.creditoId && v.estado === 'registrada') { <div class="nota">El saldo quedó en la cartera del cliente.</div> }
            </div>
            <dl class="totales">
              <dt>Subtotal</dt><dd>{{ v.subtotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</dd>
              @if (v.descuentoTotal) { <dt>Descuento</dt><dd>-{{ v.descuentoTotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</dd> }
              <dt class="total">Total</dt><dd class="total">{{ v.total | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</dd>
              @if (v.margen !== null) { <dt class="no-imprimir">Margen</dt><dd class="no-imprimir">{{ v.margen | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</dd> }
            </dl>
          </div>
          @if (v.notas) { <p>Notas: {{ v.notas }}</p> }
        </mat-card-content>
      </mat-card>

      @if ((devoluciones.value() ?? []).length > 0) {
        <h2 class="subtitulo">Devoluciones</h2>
        @for (d of devoluciones.value(); track d.id) {
          <mat-card appearance="outlined" class="devolucion">
            <mat-card-content>
              <strong>{{ d.numero }}</strong> · {{ d.fecha | date: 'medium' }} · {{ d.total | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}
              <div>{{ d.motivo }}</div>
              <small>
                @for (l of d.lineas; track l.lineaId) { {{ l.cantidad }} × {{ l.referencia }}; }
                {{ d.reintegraStock ? 'Volvió al inventario.' : 'No volvió al inventario.' }}
                @if (d.aplicadoCredito) { Bajó el crédito {{ d.aplicadoCredito | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}. }
                @if (d.reembolsado) { Se devolvieron {{ d.reembolsado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} en {{ metodo(d.metodoReembolso) }}. }
              </small>
            </mat-card-content>
          </mat-card>
        }
      }
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .acciones { display: flex; flex-wrap: wrap; gap: 8px; margin: 16px 0; }
    .peligro { color: var(--mat-sys-error); }
    .datos { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; margin-bottom: 16px; }
    .etiqueta { display: block; font: var(--mat-sys-label-medium); color: var(--mat-sys-on-surface-variant); }
    .lineas { width: 100%; border-collapse: collapse; }
    .lineas th, .lineas td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .lineas .numero { text-align: right; font-variant-numeric: tabular-nums; }
    .pie { display: flex; justify-content: space-between; gap: 24px; flex-wrap: wrap; margin-top: 16px; }
    .totales { display: grid; grid-template-columns: auto auto; gap: 4px 24px; margin: 0; }
    .totales dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
    .totales .total { font: var(--mat-sys-title-large); }
    .nota { color: var(--mat-sys-on-surface-variant); margin-top: 4px; }
    .anulada { display: flex; align-items: center; gap: 8px; padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-error-container); color: var(--mat-sys-on-error-container); }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .devolucion { margin-bottom: 8px; }
    @media print { .no-imprimir { display: none !important; } }
  `,
})
export class DetalleVenta {
  /** Viene de la ruta /ventas/:id. */
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly facturacion = FACTURACION;
  protected readonly metodo = metodoPago;
  protected readonly error = mensajeError;

  protected readonly venta = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Venta>(api(`/api/v1/ventas/${params}`)),
  });

  protected readonly devoluciones = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Devolucion[]>(api(`/api/v1/ventas/${params}/devoluciones`)),
  });

  private readonly devuelto = computed(() => {
    const r: Record<string, number> = {};
    for (const d of this.devoluciones.value() ?? []) for (const l of d.lineas) r[l.lineaId] = (r[l.lineaId] ?? 0) + l.cantidad;
    return r;
  });

  protected readonly quedaPorDevolver = computed(
    () => this.venta.value()?.lineas.some(l => l.cantidad > (this.devuelto()[l.id] ?? 0)) ?? false,
  );

  protected imprimir(): void {
    window.print();
  }

  private pedirTexto(datos: DatosTexto): Promise<string | undefined> {
    return firstValueFrom(this.dialogo.open<DialogoTexto, DatosTexto, string>(DialogoTexto, { data: datos }).afterClosed());
  }

  protected async anular(v: Venta): Promise<void> {
    const motivo = await this.pedirTexto({
      titulo: `Anular la venta ${v.numero}`,
      mensaje: 'Los productos vuelven al inventario y el dinero cobrado sale de la caja. No se puede deshacer.',
      etiqueta: 'Motivo',
      boton: 'Anular la venta',
      peligro: true,
    });
    if (!motivo) return;
    try {
      this.venta.set(await firstValueFrom(this.http.post<Venta>(api(`/api/v1/ventas/${v.id}/anular`), { motivo })));
      this.avisos.ok('Venta anulada.');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async facturar(v: Venta): Promise<void> {
    const numeroFactura = await this.pedirTexto({
      titulo: 'Registrar la factura',
      mensaje: 'Escriba el número de la factura electrónica que emitió para esta venta.',
      etiqueta: 'Número de factura',
      boton: 'Guardar',
    });
    if (!numeroFactura) return;
    try {
      this.venta.set(await firstValueFrom(this.http.put<Venta>(api(`/api/v1/ventas/${v.id}/facturacion`), { numeroFactura })));
      this.avisos.ok('Factura registrada.');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async devolver(v: Venta): Promise<void> {
    const r = await firstValueFrom(
      this.dialogo
        .open<DialogoDevolucion, DatosDevolucion, ResultadoDevolucion>(DialogoDevolucion, { data: { venta: v, devuelto: this.devuelto() }, maxWidth: '640px' })
        .afterClosed(),
    );
    if (!r) return;
    try {
      const d = await firstValueFrom(this.http.post<Devolucion>(api(`/api/v1/ventas/${v.id}/devoluciones`), r));
      this.avisos.ok(`Devolución ${d.numero} registrada.`);
      this.devoluciones.reload();
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
