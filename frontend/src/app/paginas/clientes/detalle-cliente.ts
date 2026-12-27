import { CurrencyPipe, DatePipe, UpperCasePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { Cliente, FichaCliente } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { ESTADOS_CREDITO, canalesAutorizados } from '../../core/textos';
import { AutorizacionesCliente } from './autorizaciones-cliente';
import { DatosCliente, DialogoCliente } from './dialogo-cliente';

/** Datos del cliente, su crédito (habilitado y cupo) y, con permiso de cartera, su ficha (RF-CAR-06, 19). */
@Component({
  selector: 'app-detalle-cliente',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, UpperCasePipe, MatButtonModule, MatCardModule, MatFormFieldModule,
    MatIconModule, MatInputModule, MatProgressBarModule, MatSlideToggleModule,
  ],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/clientes" aria-label="Volver a los clientes"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">{{ cliente()?.nombre ?? 'Cliente' }}</h1>
    </div>
    @if (ficha.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (ficha.error()) { <p class="negativo">{{ error(ficha.error()) }}</p> }

    @if (cliente(); as c) {
      <div class="columnas">
        <mat-card appearance="outlined">
          <mat-card-header>
            <mat-card-title>Datos</mat-card-title>
          </mat-card-header>
          <mat-card-content>
            <dl class="datos">
              <dt>Documento</dt><dd>{{ c.tipoDocumento | uppercase }} {{ c.numeroDocumento }}</dd>
              <dt>Teléfono</dt><dd>{{ c.telefono || '—' }}</dd>
              <dt>WhatsApp</dt><dd>{{ c.whatsapp || '—' }}</dd>
              <dt>Correo</dt><dd>{{ c.email || '—' }}</dd>
              <dt>Dirección</dt><dd>{{ c.direccion || '—' }} @if (c.ciudad) { · {{ c.ciudad }} }</dd>
              <dt>Autorizaciones</dt>
              <dd>
                Uso de datos: {{ c.autorizaDatos ? 'sí' : 'no' }} @if (c.fechaAutorizacion) { <small>desde {{ c.fechaAutorizacion | date: 'mediumDate' }}</small> }
                <br />Canales de cobro: {{ canales(c) }}
              </dd>
              @if (c.notas) { <dt>Notas</dt><dd>{{ c.notas }}</dd> }
            </dl>
          </mat-card-content>
          <mat-card-actions>
            <button mat-button (click)="editar(c)"><mat-icon>edit</mat-icon> Editar</button>
            <button mat-button (click)="verAutorizaciones(c)"><mat-icon>verified_user</mat-icon> Ver autorizaciones</button>
          </mat-card-actions>
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-header>
            <mat-card-title>Crédito</mat-card-title>
          </mat-card-header>
          <mat-card-content>
            @if (sesion.tiene('cartera.gestionar')) {
              <mat-slide-toggle [formControl]="habilitado">Puede comprar a crédito</mat-slide-toggle>
              <mat-form-field class="cupo">
                <mat-label>Cupo (0 = sin tope)</mat-label>
                <input matInput type="number" min="0" step="10000" [formControl]="cupo" />
              </mat-form-field>
              <button mat-stroked-button (click)="guardarCredito(c)" [disabled]="guardando()">Guardar crédito</button>
            } @else {
              <p>{{ c.creditoHabilitado ? 'Habilitado' : 'No habilitado' }} @if (c.creditoHabilitado) { · cupo {{ c.cupoCredito ? (c.cupoCredito | currency: 'COP' : 'symbol-narrow' : '1.0-0') : 'sin tope' }} }</p>
            }
            @if (ficha.value()?.cartera; as f) {
              <div class="tarjetas resumen">
                <div><div class="etiqueta">Debe</div><div class="valor">{{ f.saldoTotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div></div>
                <div><div class="etiqueta">Créditos activos</div><div class="valor">{{ f.creditosActivos }}</div></div>
                @if (f.cupoDisponible !== null) {
                  <div><div class="etiqueta">Cupo disponible</div><div class="valor">{{ f.cupoDisponible | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div></div>
                }
              </div>
            }
          </mat-card-content>
        </mat-card>
      </div>

      @if (ficha.value()?.cartera; as f) {
        <h2 class="subtitulo">Créditos</h2>
        @for (cr of f.creditos; track cr.id) {
          <a class="credito" [routerLink]="['/cartera', cr.id]">
            <span><strong>Venta {{ cr.ventaNumero }}</strong> · {{ cr.creadoEn | date: 'mediumDate' }}</span>
            <span>{{ cr.valorTotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</span>
            <span>@if (cr.estado === 'al_dia' || cr.estado === 'vencido') { Saldo {{ cr.saldo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} }</span>
            <span [class.negativo]="cr.estado === 'vencido'">{{ estados[cr.estado] }} @if (cr.diasMora > 0) { ({{ cr.diasMora }} días) }</span>
          </a>
        } @empty {
          <p class="vacio">No tiene créditos.</p>
        }
      }
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    mat-card-header { margin-bottom: 12px; }
    .columnas { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 16px; margin-top: 16px; align-items: start; }
    .datos { display: grid; grid-template-columns: auto 1fr; gap: 6px 16px; margin: 0; }
    .datos dt { color: var(--mat-sys-on-surface-variant); }
    .datos dd { margin: 0; }
    .cupo { display: block; width: 100%; margin-top: 16px; }
    .resumen { margin-top: 16px; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .credito { display: grid; grid-template-columns: 2fr 1fr 1fr 1fr; gap: 8px; padding: 12px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; margin-bottom: 8px; color: inherit; text-decoration: none; }
    .credito:hover { background: var(--mat-sys-surface-container-high); }
    @media (max-width: 700px) { .credito { grid-template-columns: 1fr 1fr; } }
    .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class DetalleCliente {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_CREDITO;
  protected readonly canales = canalesAutorizados;
  protected readonly guardando = signal(false);
  protected readonly habilitado = new FormControl(false, { nonNullable: true });
  protected readonly cupo = new FormControl(0, { nonNullable: true });

  protected readonly ficha = consulta({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<FichaCliente>(api(`/api/v1/clientes/${params}/ficha`)),
  });
  protected readonly cliente = computed(() => this.ficha.value()?.cliente);

  constructor() {
    effect(() => {
      const c = this.cliente();
      if (!c) return;
      this.habilitado.setValue(c.creditoHabilitado);
      this.cupo.setValue(c.cupoCredito);
    });
  }

  protected async editar(c: Cliente): Promise<void> {
    const r = await firstValueFrom(
      this.dialogo.open<DialogoCliente, DatosCliente, Cliente>(DialogoCliente, { data: { cliente: c } }).afterClosed(),
    );
    if (r) {
      this.ficha.update(f => ({ ...f, cliente: r }));
      this.avisos.ok('Cliente actualizado.');
    }
  }

  protected verAutorizaciones(c: Cliente): void {
    this.dialogo.open(AutorizacionesCliente, { data: { id: c.id, nombre: c.nombre } });
  }

  protected async guardarCredito(c: Cliente): Promise<void> {
    this.guardando.set(true);
    try {
      await firstValueFrom(
        this.http.put<Cliente>(api(`/api/v1/clientes/${c.id}/credito`), {
          creditoHabilitado: this.habilitado.value,
          cupoCredito: Math.max(0, Number(this.cupo.value) || 0),
        }),
      );
      this.ficha.reload();
      this.avisos.ok('Crédito del cliente actualizado.');
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.guardando.set(false);
    }
  }
}
