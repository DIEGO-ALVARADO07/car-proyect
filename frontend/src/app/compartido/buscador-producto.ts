import { DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule, MatAutocompleteSelectedEvent } from '@angular/material/autocomplete';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { debounceTime, distinctUntilChanged, map, of } from 'rxjs';
import { api } from '../core/api';
import { Producto } from '../core/modelos';

/** Campo para buscar un producto (referencia, nombre, vehículo…) y elegirlo; se limpia al elegir. */
@Component({
  selector: 'app-buscador-producto',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, DecimalPipe, MatAutocompleteModule, MatFormFieldModule, MatIconModule, MatInputModule],
  template: `
    <mat-form-field class="ancho">
      <mat-label>{{ etiqueta() }}</mat-label>
      <mat-icon matPrefix>search</mat-icon>
      <input matInput [formControl]="texto" [matAutocomplete]="auto" autocomplete="off" />
      <mat-autocomplete #auto="matAutocomplete" autoActiveFirstOption [displayWith]="sinTexto" (optionSelected)="elegir($event)">
        @for (p of encontrados.value() ?? []; track p.id) {
          <mat-option [value]="p">
            <strong>{{ p.referencia }}</strong> {{ p.nombre }} <small>· stock {{ p.stock | number: '1.0-2' }}</small>
          </mat-option>
        }
      </mat-autocomplete>
    </mat-form-field>
  `,
  styles: `.ancho { width: 100%; }`,
})
export class BuscadorProducto {
  readonly etiqueta = input('Agregar producto (referencia o nombre)');
  readonly elegido = output<Producto>();

  private readonly http = inject(HttpClient);
  protected readonly sinTexto = () => '';
  protected readonly texto = new FormControl<string | Producto>('', { nonNullable: true });
  private readonly busqueda = toSignal(
    this.texto.valueChanges.pipe(
      map(v => (typeof v === 'string' ? v.trim() : '')),
      debounceTime(250),
      distinctUntilChanged(),
    ),
    { initialValue: '' },
  );

  protected readonly encontrados = rxResource({
    params: () => this.busqueda(),
    stream: ({ params }) =>
      params.length < 2
        ? of([] as Producto[])
        : this.http.get<Producto[]>(api('/api/v1/productos/buscar'), { params: new HttpParams().set('q', params).set('limite', 10) }),
  });

  protected elegir(e: MatAutocompleteSelectedEvent): void {
    this.elegido.emit(e.option.value as Producto);
    this.texto.setValue('');
  }
}
