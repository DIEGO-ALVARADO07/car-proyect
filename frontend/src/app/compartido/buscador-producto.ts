import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule, MatAutocompleteSelectedEvent } from '@angular/material/autocomplete';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { of } from 'rxjs';
import { api } from '../core/api';
import { consulta } from '../core/consulta';
import { textoDe } from '../core/filtros';
import { Producto } from '../core/modelos';

/** Campo para buscar un producto (referencia, nombre, vehículo…) y elegirlo; se limpia al elegir. */
@Component({
  selector: 'app-buscador-producto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, CurrencyPipe, DecimalPipe, MatAutocompleteModule, MatFormFieldModule, MatIconModule, MatInputModule],
  template: `
    <mat-form-field class="ancho">
      <mat-label>{{ etiqueta() }}</mat-label>
      <mat-icon matPrefix>search</mat-icon>
      <input matInput [formControl]="texto" [matAutocomplete]="auto" autocomplete="off" />
      <mat-autocomplete #auto="matAutocomplete" autoActiveFirstOption [displayWith]="sinTexto" (optionSelected)="elegir($event)">
        @for (p of encontrados.value() ?? []; track p.id) {
          <mat-option [value]="p" [disabled]="paraVender() && !vendible(p)">
            <div class="opcion">
              <span><strong>{{ p.referencia }}</strong> {{ p.nombre }}</span>
              <span class="detalle">
                @if (paraVender() && p.precioVenta !== null) { {{ p.precioVenta | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} · }
                stock {{ p.stock | number: '1.0-2' }}
                @if (paraVender() && !vendible(p)) { · sin precio o inactivo }
              </span>
            </div>
          </mat-option>
        }
      </mat-autocomplete>
    </mat-form-field>
  `,
  styles: `
    .ancho { width: 100%; }
    .opcion { display: flex; flex-direction: column; line-height: 1.3; padding: 4px 0; }
    .detalle { font-size: 12px; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class BuscadorProducto {
  readonly etiqueta = input('Agregar producto (referencia o nombre)');
  /** Muestra el precio y no deja elegir lo que no se puede vender (sin precio o inactivo). */
  readonly paraVender = input(false);
  readonly elegido = output<Producto>();

  private readonly http = inject(HttpClient);
  protected readonly sinTexto = () => '';
  protected readonly texto = new FormControl<string | Producto>('', { nonNullable: true });
  private readonly busqueda = textoDe(this.texto);

  protected readonly encontrados = consulta({
    params: () => this.busqueda(),
    stream: ({ params }) =>
      params.length < 2
        ? of([] as Producto[])
        : this.http.get<Producto[]>(api('/api/v1/productos/buscar'), { params: new HttpParams().set('q', params).set('limite', 10) }),
  });

  protected vendible(p: Producto): boolean {
    return p.estado === 'activo' && p.precioVenta !== null;
  }

  protected elegir(e: MatAutocompleteSelectedEvent): void {
    this.elegido.emit(e.option.value as Producto);
    this.texto.setValue('');
  }
}
