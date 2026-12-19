import { CurrencyPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Marca, Proveedor } from '../../core/modelos';
import { DialogoProveedor } from './proveedores';

interface GrupoMarca {
  marcaId: string | null;
  marcaNombre: string | null;
  productos: { id: string; referencia: string; nombre: string | null; estado: string; precioVenta: number | null; referenciaProveedor: string | null; costo: number | null; esPrincipal: boolean }[];
}

/** RF-PRV-01 a 03: ficha del proveedor, las marcas que maneja y los productos que surte. */
@Component({
  selector: 'app-detalle-proveedor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatProgressBarModule, MatSelectModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/proveedores" aria-label="Volver a los proveedores"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">{{ proveedor.value()?.nombre }} @if (proveedor.value()?.codigo) { <small>({{ proveedor.value()?.codigo }})</small> }</h1>
    </div>
    @if (proveedor.isLoading() && !proveedor.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (proveedor.error()) { <p class="negativo">{{ error(proveedor.error()) }}</p> }

    @if (proveedor.value(); as p) {
      <div class="columnas">
        <mat-card appearance="outlined">
          <mat-card-content>
            <dl class="datos">
              <dt>NIT</dt><dd>{{ p.nit ?? '—' }}</dd>
              <dt>Contacto</dt><dd>{{ p.contactoNombre ?? '—' }}</dd>
              <dt>Teléfono</dt><dd>{{ p.telefono ?? '—' }} @if (p.whatsapp) { · WhatsApp {{ p.whatsapp }} }</dd>
              <dt>Correo</dt><dd>{{ p.email ?? '—' }}</dd>
              <dt>Dirección</dt><dd>{{ p.direccion ?? '—' }} @if (p.ciudad) { · {{ p.ciudad }} }</dd>
              <dt>Crédito</dt><dd>{{ p.diasCredito ? p.diasCredito + ' días' : 'De contado' }}</dd>
              @if (p.notas) { <dt>Notas</dt><dd>{{ p.notas }}</dd> }
              <dt>Estado</dt><dd>{{ p.activo ? 'Activo' : 'Inactivo' }}</dd>
            </dl>
          </mat-card-content>
          <mat-card-actions><button mat-button (click)="editar(p)"><mat-icon>edit</mat-icon> Editar</button></mat-card-actions>
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>Marcas que maneja</mat-card-title></mat-card-header>
          <mat-card-content>
            <p class="nota">Se usan para sugerir este proveedor en los productos de esas marcas.</p>
            <mat-form-field class="ancho">
              <mat-label>Marcas</mat-label>
              <mat-select multiple [value]="elegidas()" (selectionChange)="elegidas.set($event.value)">
                @for (m of todas.value() ?? []; track m.id) { <mat-option [value]="m.id">{{ m.nombre }}</mat-option> }
              </mat-select>
            </mat-form-field>
            <button mat-stroked-button (click)="guardarMarcas(p)" [disabled]="!cambiaron() || ocupado()">Guardar marcas</button>
          </mat-card-content>
        </mat-card>
      </div>

      <h2 class="subtitulo">Productos que surte</h2>
      @for (g of productos.value() ?? []; track g.marcaId ?? 'sin') {
        <h3 class="marca">{{ g.marcaNombre ?? 'Sin marca' }} <small>({{ g.productos.length }})</small></h3>
        <div class="tabla-ancha">
          <table class="tabla">
            <thead><tr><th>Referencia</th><th>Producto</th><th>Ref. proveedor</th><th class="numero">Costo</th><th class="numero">Precio</th><th></th></tr></thead>
            <tbody>
              @for (x of g.productos; track x.id) {
                <tr>
                  <td><a [routerLink]="['/productos', x.id]">{{ x.referencia }}</a></td>
                  <td>{{ x.nombre }} @if (x.estado !== 'activo') { <small>· {{ x.estado }}</small> }</td>
                  <td>{{ x.referenciaProveedor }}</td>
                  <td class="numero">{{ x.costo !== null ? (x.costo | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '' }}</td>
                  <td class="numero">{{ x.precioVenta !== null ? (x.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '' }}</td>
                  <td>@if (x.esPrincipal) { <span class="principal">principal</span> }</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @empty {
        <p class="nota">Todavía no surte ningún producto. Se le asignan desde la ficha de cada producto.</p>
      }
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; margin-bottom: 16px; }
    .encabezado h1 { margin: 0; }
    .columnas { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 16px; align-items: start; }
    .datos { display: grid; grid-template-columns: auto 1fr; gap: 6px 16px; margin: 0; }
    .datos dt { color: var(--mat-sys-on-surface-variant); }
    .datos dd { margin: 0; }
    mat-card-header { margin-bottom: 8px; }
    .ancho { width: 100%; }
    .nota, small { color: var(--mat-sys-on-surface-variant); }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .marca { font: var(--mat-sys-title-small); margin: 16px 0 4px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; }
    .principal { font: var(--mat-sys-label-small); padding: 2px 8px; border-radius: 8px; background: var(--mat-sys-primary-container); color: var(--mat-sys-on-primary-container); }
  `,
})
export class DetalleProveedor {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly ocupado = signal(false);
  protected readonly elegidas = signal<string[]>([]);
  private readonly guardadas = signal<string[]>([]);

  protected readonly proveedor = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Proveedor>(api(`/api/v1/proveedores/${params}`)),
  });
  protected readonly todas = rxResource({ stream: () => this.http.get<Marca[]>(api('/api/v1/marcas')) });
  private readonly suyas = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Marca[]>(api(`/api/v1/proveedores/${params}/marcas`)),
  });
  protected readonly productos = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<GrupoMarca[]>(api(`/api/v1/proveedores/${params}/productos`)),
  });

  constructor() {
    effect(() => {
      const ids = (this.suyas.value() ?? []).map(m => m.id);
      this.elegidas.set(ids);
      this.guardadas.set(ids);
    });
  }

  protected cambiaron(): boolean {
    return [...this.elegidas()].sort().join() !== [...this.guardadas()].sort().join();
  }

  protected async guardarMarcas(p: Proveedor): Promise<void> {
    this.ocupado.set(true);
    try {
      await firstValueFrom(this.http.put(api(`/api/v1/proveedores/${p.id}/marcas`), { marcaIds: this.elegidas() }));
      this.avisos.ok('Marcas guardadas.');
      this.suyas.reload();
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async editar(p: Proveedor): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open(DialogoProveedor, { data: p }).afterClosed());
    if (r) {
      this.avisos.ok('Proveedor actualizado.');
      this.proveedor.reload();
    }
  }
}
