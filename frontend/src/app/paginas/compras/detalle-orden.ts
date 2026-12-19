import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { descargar } from '../../core/descargas';
import { OrdenCompra, Recepcion } from '../../core/modelos';
import { ESTADOS_ORDEN } from '../../core/textos';

/** RF-COM-05, 06: la orden con lo pedido, lo recibido y lo pendiente; enviarla, cancelarla o recibir la mercancía. */
@Component({
  selector: 'app-detalle-orden',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatIconModule, MatProgressBarModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/compras/ordenes" aria-label="Volver a las órdenes"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Orden {{ orden.value()?.numero }}</h1>
    </div>
    @if (orden.isLoading() && !orden.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (orden.error()) { <p class="negativo">{{ error(orden.error()) }}</p> }

    @if (orden.value(); as o) {
      <p class="resumen">
        <strong>{{ o.proveedorNombre }}</strong> · {{ estados[o.estado] }} · {{ o.fecha | date: 'mediumDate' }}
        @if (o.fechaEsperada) { · llega el {{ o.fechaEsperada | date: 'mediumDate' }} }
        @if (o.enviadaEn) { · enviada {{ o.enviadaEn | date: 'medium' }} }
      </p>
      @if (o.notas) { <p>{{ o.notas }}</p> }
      <div class="acciones">
        @if (o.estado === 'borrador') {
          <a mat-stroked-button [routerLink]="['/compras/ordenes', o.id, 'editar']"><mat-icon>edit</mat-icon> Editar</a>
          <button mat-flat-button (click)="accion(o, 'enviada', 'Orden marcada como enviada.')" [disabled]="ocupado()"><mat-icon>send</mat-icon> Marcar como enviada</button>
        }
        @if (o.estado !== 'recibida' && o.estado !== 'cancelada') {
          <button mat-flat-button (click)="recibir(o)" [disabled]="ocupado()"><mat-icon>inventory</mat-icon> Recibir mercancía</button>
        }
        <button mat-stroked-button (click)="excel(o)"><mat-icon>download</mat-icon> Excel para el proveedor</button>
        @if (o.estado === 'borrador' || o.estado === 'enviada') {
          <button mat-button class="peligro" (click)="accion(o, 'cancelar', 'Orden cancelada.')" [disabled]="ocupado()">Cancelar la orden</button>
        }
      </div>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>Referencia</th><th>Producto</th><th>Ref. proveedor</th><th class="numero">Pedido</th><th class="numero">Recibido</th><th class="numero">Pendiente</th><th class="numero">Costo</th></tr></thead>
          <tbody>
            @for (l of o.lineas; track l.id) {
              <tr>
                <td><a [routerLink]="['/productos', l.productoId]">{{ l.referencia }}</a></td>
                <td>{{ l.nombre }}</td>
                <td>{{ l.referenciaProveedor }}</td>
                <td class="numero">{{ l.cantidadPedida | number: '1.0-2' }}</td>
                <td class="numero">{{ l.cantidadRecibida | number: '1.0-2' }}</td>
                <td class="numero" [class.negativo]="l.pendiente > 0 && o.estado !== 'borrador'">{{ l.pendiente | number: '1.0-2' }}</td>
                <td class="numero">{{ l.costoUnitario !== null ? (l.costoUnitario | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '' }}</td>
              </tr>
            }
          </tbody>
          <tfoot><tr><td colspan="6" class="numero">Total estimado</td><td class="numero"><strong>{{ o.totalEstimado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong></td></tr></tfoot>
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
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; }
  `,
})
export class DetalleOrden {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_ORDEN;
  protected readonly ocupado = signal(false);

  protected readonly orden = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<OrdenCompra>(api(`/api/v1/compras/ordenes/${params}`)),
  });

  protected async accion(o: OrdenCompra, accion: 'enviada' | 'cancelar', mensaje: string): Promise<void> {
    this.ocupado.set(true);
    try {
      this.orden.set(await firstValueFrom(this.http.post<OrdenCompra>(api(`/api/v1/compras/ordenes/${o.id}/${accion}`), {})));
      this.avisos.ok(mensaje);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  /** Crea la recepción con lo pendiente de la orden y abre la pantalla de revisión. */
  protected async recibir(o: OrdenCompra): Promise<void> {
    this.ocupado.set(true);
    try {
      const r = await firstValueFrom(
        this.http.post<Recepcion>(api('/api/v1/compras/recepciones'), { proveedorId: o.proveedorId, ordenCompraId: o.id }),
      );
      await this.router.navigate(['/compras/recepciones', r.id]);
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async excel(o: OrdenCompra): Promise<void> {
    try {
      await descargar(this.http, `/api/v1/compras/ordenes/${o.id}/excel`, undefined, `orden-${o.numero}.xlsx`);
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
