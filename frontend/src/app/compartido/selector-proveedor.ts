import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { map } from 'rxjs';
import { api } from '../core/api';
import { Pagina, Proveedor } from '../core/modelos';

/** Lista desplegable de los proveedores activos. Uso: <app-selector-proveedor [(valor)]="proveedorId" />. */
@Component({
  selector: 'app-selector-proveedor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatFormFieldModule, MatSelectModule],
  template: `
    <mat-form-field class="ancho">
      <mat-label>{{ etiqueta() }}</mat-label>
      <mat-select [value]="valor()" (selectionChange)="valor.set($event.value)" [disabled]="deshabilitado()" [required]="!opcional()">
        @if (opcional()) { <mat-option [value]="null">Todos</mat-option> }
        @for (p of proveedores.value() ?? []; track p.id) {
          <mat-option [value]="p.id">{{ p.nombre }} @if (p.codigo) { ({{ p.codigo }}) }</mat-option>
        }
      </mat-select>
    </mat-form-field>
  `,
  styles: `.ancho { width: 100%; }`,
})
export class SelectorProveedor {
  readonly valor = model<string | null>(null);
  readonly etiqueta = input('Proveedor');
  readonly opcional = input(false);
  readonly deshabilitado = input(false);

  private readonly http = inject(HttpClient);
  protected readonly proveedores = rxResource({
    stream: () =>
      this.http
        .get<Pagina<Proveedor>>(api('/api/v1/proveedores'), { params: new HttpParams().set('activo', true).set('tamano', 100) })
        .pipe(map(p => p.items)),
  });
}
