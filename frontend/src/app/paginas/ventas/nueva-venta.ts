import { CurrencyPipe, DatePipe, DecimalPipe, UpperCasePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatAutocompleteModule, MatAutocompleteSelectedEvent } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, firstValueFrom, map, of, startWith } from 'rxjs';
import { api, codigoError, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { fechaIso, hoy, sumarDias } from '../../core/fechas';
import { ClienteResumen, MetodoPago, Pagina, PlanCredito, Producto, Venta } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { METODOS_PAGO } from '../../core/textos';
import { DialogoCliente } from '../clientes/dialogo-cliente';

interface LineaCarrito {
  producto: Producto;
  cantidad: number;
  descuento: number;
}

interface PagoCarrito {
  metodoPago: MetodoPago;
  valor: number;
  referencia: string;
}

const COP = 'COP';

/** RF-VEN-01 a 09: punto de venta. Contado con uno o varios medios de pago, o crédito con plan de cuotas. */
@Component({
  selector: 'app-nueva-venta',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, RouterLink, CurrencyPipe, DatePipe, DecimalPipe, UpperCasePipe, MatAutocompleteModule, MatButtonModule,
    MatButtonToggleModule, MatCardModule, MatDatepickerModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatSelectModule, MatTooltipModule,
  ],
  template: `
    <h1 class="titulo-pagina">Nueva venta</h1>

    @if (cajaAbierta() === false) {
      <mat-card appearance="outlined" class="aviso-caja">
        <mat-card-content>
          <mat-icon>info</mat-icon>
          <span>Para vender necesita tener la caja abierta.</span>
          <a mat-flat-button routerLink="/caja">Abrir la caja</a>
        </mat-card-content>
      </mat-card>
    }

    <div class="venta">
      <section class="productos">
        <mat-form-field class="buscador">
          <mat-label>Buscar producto por referencia o nombre</mat-label>
          <mat-icon matPrefix>search</mat-icon>
          <input matInput [formControl]="buscarProducto" [matAutocomplete]="autoProducto" autocomplete="off" />
          <mat-autocomplete #autoProducto="matAutocomplete" autoActiveFirstOption [displayWith]="sinTexto"
            (optionSelected)="agregar($event)">
            @for (p of encontrados.value() ?? []; track p.id) {
              <mat-option [value]="p" [disabled]="!vendible(p)">
                <div class="opcion">
                  <span><strong>{{ p.referencia }}</strong> {{ p.nombre }}</span>
                  <span class="detalle">
                    @if (p.precioVenta !== null) { {{ p.precioVenta | currency: cop : 'symbol-narrow' : '1.0-0' }} · }
                    stock {{ p.stock | number: '1.0-2' }}
                    @if (!vendible(p)) { · sin precio o inactivo }
                  </span>
                </div>
              </mat-option>
            }
          </mat-autocomplete>
        </mat-form-field>

        @if (lineas().length === 0) {
          <p class="vacio">Busque un producto y selecciónelo para agregarlo a la venta.</p>
        } @else {
          <div class="tabla-ancha">
            <table class="carrito">
              <thead>
                <tr><th>Producto</th><th class="numero">Cantidad</th><th class="numero">Precio</th><th class="numero">Descuento</th><th class="numero">Subtotal</th><th></th></tr>
              </thead>
              <tbody>
                @for (l of lineas(); track l.producto.id; let i = $index) {
                  <tr>
                    <td>
                      <strong>{{ l.producto.referencia }}</strong> {{ l.producto.nombre }}
                      @if (l.cantidad > l.producto.stock) {
                        <mat-icon class="alerta" matTooltip="Hay {{ l.producto.stock }} en stock">warning</mat-icon>
                      }
                    </td>
                    <td class="numero"><input class="celda" type="number" min="0.01" step="1" [value]="l.cantidad" (change)="cambiar(i, 'cantidad', $event)" aria-label="Cantidad" /></td>
                    <td class="numero">{{ l.producto.precioVenta | currency: cop : 'symbol-narrow' : '1.0-0' }}</td>
                    <td class="numero"><input class="celda" type="number" min="0" step="100" [value]="l.descuento" (change)="cambiar(i, 'descuento', $event)" aria-label="Descuento en pesos" /></td>
                    <td class="numero">{{ subtotalLinea(l) | currency: cop : 'symbol-narrow' : '1.0-0' }}</td>
                    <td><button mat-icon-button (click)="quitar(i)" aria-label="Quitar"><mat-icon>delete</mat-icon></button></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </section>

      <section class="resumen">
        <mat-card appearance="outlined">
          <mat-card-content>
            <mat-button-toggle-group [value]="tipo()" (change)="cambiarTipo($event.value)" class="tipo" aria-label="Tipo de venta">
              <mat-button-toggle value="contado">Contado</mat-button-toggle>
              <mat-button-toggle value="credito">Crédito</mat-button-toggle>
            </mat-button-toggle-group>

            @if (cliente(); as c) {
              <div class="cliente">
                <mat-icon>person</mat-icon>
                <div class="crece"><strong>{{ c.nombre }}</strong><br /><small>{{ c.tipoDocumento | uppercase }} {{ c.numeroDocumento }}</small></div>
                <button mat-icon-button (click)="cliente.set(null)" aria-label="Quitar el cliente"><mat-icon>close</mat-icon></button>
              </div>
            } @else {
              <div class="fila">
                <mat-form-field class="crece">
                  <mat-label>Cliente {{ tipo() === 'credito' ? '' : '(opcional)' }}</mat-label>
                  <input matInput [formControl]="buscarCliente" [matAutocomplete]="autoCliente" autocomplete="off" placeholder="Nombre o documento" />
                  <mat-autocomplete #autoCliente="matAutocomplete" [displayWith]="sinTexto" (optionSelected)="elegirCliente($event)">
                    @for (c of clientes.value() ?? []; track c.id) {
                      <mat-option [value]="c">{{ c.nombre }} · {{ c.numeroDocumento }}</mat-option>
                    }
                  </mat-autocomplete>
                </mat-form-field>
                <button mat-icon-button (click)="nuevoCliente()" matTooltip="Cliente nuevo" aria-label="Cliente nuevo"><mat-icon>person_add</mat-icon></button>
              </div>
            }

            <mat-form-field class="ancho">
              <mat-label>Descuento general (pesos)</mat-label>
              <input matInput type="number" min="0" step="100" [formControl]="descuentoGeneral" />
            </mat-form-field>

            <dl class="totales">
              <dt>Subtotal</dt><dd>{{ subtotal() | currency: cop : 'symbol-narrow' : '1.0-0' }}</dd>
              @if (descuentos() > 0) { <dt>Descuentos</dt><dd>-{{ descuentos() | currency: cop : 'symbol-narrow' : '1.0-0' }}</dd> }
              <dt class="total">Total</dt><dd class="total">{{ total() | currency: cop : 'symbol-narrow' : '1.0-0' }}</dd>
            </dl>

            @if (tipo() === 'contado') {
              <h3>Pago</h3>
              @for (p of pagos(); track $index; let i = $index) {
                <div class="fila">
                  <mat-form-field class="metodo">
                    <mat-label>Método</mat-label>
                    <mat-select [value]="p.metodoPago" (selectionChange)="cambiarPago(i, 'metodoPago', $event.value)">
                      @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
                    </mat-select>
                  </mat-form-field>
                  @if (i === 0) {
                    <div class="crece valor-fijo">{{ valorPago(0) | currency: cop : 'symbol-narrow' : '1.0-0' }}</div>
                  } @else {
                    <mat-form-field class="crece">
                      <mat-label>Valor</mat-label>
                      <input matInput type="number" min="0" [value]="p.valor" (change)="cambiarPago(i, 'valor', $any($event.target).value)" />
                    </mat-form-field>
                    <button mat-icon-button (click)="quitarPago(i)" aria-label="Quitar el pago"><mat-icon>close</mat-icon></button>
                  }
                </div>
                @if (p.metodoPago !== 'efectivo') {
                  <mat-form-field class="ancho">
                    <mat-label>Referencia (opcional)</mat-label>
                    <input matInput [value]="p.referencia" (change)="cambiarPago(i, 'referencia', $any($event.target).value)" maxlength="60" />
                  </mat-form-field>
                }
              }
              <button mat-button (click)="agregarPago()"><mat-icon>add</mat-icon> Pagar con otro método</button>
              @if (efectivoACobrar() > 0) {
                <div class="fila">
                  <mat-form-field class="crece">
                    <mat-label>Recibido en efectivo</mat-label>
                    <input matInput type="number" min="0" [formControl]="recibido" />
                  </mat-form-field>
                  @if (cambio() >= 0 && recibido.value) {
                    <div class="crece cambio">Cambio: <strong>{{ cambio() | currency: cop : 'symbol-narrow' : '1.0-0' }}</strong></div>
                  }
                </div>
              }
            } @else {
              <h3>Crédito</h3>
              <form [formGroup]="credito" class="credito">
                <div class="fila">
                  <mat-form-field class="crece">
                    <mat-label>Cuota inicial</mat-label>
                    <input matInput type="number" min="0" formControlName="cuotaInicial" />
                  </mat-form-field>
                  @if ((credito.value.cuotaInicial ?? 0) > 0) {
                    <mat-form-field class="metodo">
                      <mat-label>Método</mat-label>
                      <mat-select formControlName="metodoInicial">
                        @for (m of metodos; track m.valor) { <mat-option [value]="m.valor">{{ m.texto }}</mat-option> }
                      </mat-select>
                    </mat-form-field>
                  }
                </div>
                <div class="fila">
                  <mat-form-field class="crece">
                    <mat-label>Cuotas</mat-label>
                    <input matInput type="number" min="1" max="60" formControlName="numeroCuotas" />
                  </mat-form-field>
                  <mat-form-field class="crece">
                    <mat-label>Frecuencia</mat-label>
                    <mat-select formControlName="frecuencia">
                      <mat-option value="unica">Un solo pago</mat-option>
                      <mat-option value="semanal">Semanal</mat-option>
                      <mat-option value="quincenal">Quincenal</mat-option>
                      <mat-option value="mensual">Mensual</mat-option>
                    </mat-select>
                  </mat-form-field>
                </div>
                <mat-form-field class="ancho">
                  <mat-label>Primer vencimiento</mat-label>
                  <input matInput [matDatepicker]="selector" formControlName="primerVencimiento" [min]="manana" />
                  <mat-datepicker-toggle matIconSuffix [for]="selector" />
                  <mat-datepicker #selector />
                </mat-form-field>
              </form>
              @if (plan.value(); as pl) {
                <div class="plan">
                  <p>Interés {{ pl.tasaInteresMensualPct | number: '1.0-2' }}% mensual ({{ pl.tasaEfectivaAnualPct | number: '1.0-2' }}% E.A.). Total a pagar a crédito: <strong>{{ pl.total | currency: cop : 'symbol-narrow' : '1.0-0' }}</strong></p>
                  <table>
                    <thead><tr><th>#</th><th>Vence</th><th class="numero">Cuota</th></tr></thead>
                    <tbody>
                      @for (c of pl.cuotas; track c.numero) {
                        <tr><td>{{ c.numero }}</td><td>{{ c.fechaVencimiento | date: 'mediumDate' }}</td><td class="numero">{{ c.valor | currency: cop : 'symbol-narrow' : '1.0-0' }}</td></tr>
                      }
                    </tbody>
                  </table>
                </div>
              }
              @if (plan.error()) { <p class="negativo">{{ errorPlan() }}</p> }
            }

            <mat-form-field class="ancho">
              <mat-label>Notas (opcional)</mat-label>
              <input matInput [formControl]="notas" maxlength="300" />
            </mat-form-field>

            @if (problema(); as p) { <p class="negativo">{{ p }}</p> }

            <button mat-flat-button class="registrar" (click)="registrar()" [disabled]="!!problema() || guardando() || cajaAbierta() === false">
              <mat-icon>check</mat-icon> Registrar venta
            </button>
          </mat-card-content>
        </mat-card>
      </section>
    </div>
  `,
  styles: `
    :host { display: block; container-type: inline-size; }
    .venta { display: grid; grid-template-columns: minmax(0, 1fr) 360px; gap: 16px; align-items: start; }
    /* Según el espacio libre (el menú lateral ocupa parte de la ventana), no según la ventana. */
    @container (max-width: 860px) { .venta { grid-template-columns: 1fr; } }
    .buscador, .ancho { width: 100%; }
    .opcion { display: flex; flex-direction: column; line-height: 1.3; padding: 4px 0; }
    .opcion .detalle { font-size: 12px; color: var(--mat-sys-on-surface-variant); }
    .vacio { color: var(--mat-sys-on-surface-variant); padding: 24px 0; }
    .carrito { width: 100%; border-collapse: collapse; }
    .carrito th, .carrito td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .carrito th.numero, .carrito td.numero { text-align: right; }
    .celda { width: 76px; text-align: right; padding: 6px; font: inherit; border: 1px solid var(--mat-sys-outline-variant); border-radius: 4px; background: transparent; color: inherit; }
    .alerta { color: #b26a00; vertical-align: middle; font-size: 18px; width: 18px; height: 18px; }
    .tipo { width: 100%; margin-bottom: 16px; }
    .tipo mat-button-toggle { flex: 1; }
    .fila { display: flex; gap: 8px; align-items: center; }
    .crece { flex: 1; min-width: 0; }
    .metodo { width: 150px; }
    .valor-fijo { text-align: right; padding-bottom: 20px; font-weight: 500; }
    .cambio { padding-bottom: 20px; }
    .cliente { display: flex; gap: 8px; align-items: center; margin-bottom: 16px; }
    .totales { display: grid; grid-template-columns: 1fr auto; gap: 4px 12px; margin: 0 0 8px; }
    .totales dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
    .totales .total { font: var(--mat-sys-title-large); }
    h3 { font: var(--mat-sys-title-small); margin: 12px 0 8px; }
    .plan { font-size: 13px; margin-bottom: 12px; }
    .plan table { width: 100%; border-collapse: collapse; }
    .plan td, .plan th { padding: 2px 4px; text-align: left; }
    .plan .numero { text-align: right; }
    .registrar { width: 100%; height: 48px; }
    .resumen mat-form-field { margin-bottom: 8px; }
    .aviso-caja { margin-bottom: 16px; }
    .aviso-caja mat-card-content { display: flex; align-items: center; gap: 12px; }
    .aviso-caja span { flex: 1; }
  `,
})
export class NuevaVenta {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  private readonly router = inject(Router);
  private readonly sesion = inject(Sesion);

  protected readonly cop = COP;
  protected readonly metodos = METODOS_PAGO;
  protected readonly manana = sumarDias(hoy(), 1);
  protected readonly sinTexto = () => '';

  protected readonly cajaAbierta = signal<boolean | null>(null);
  protected readonly guardando = signal(false);
  protected readonly tipo = signal<'contado' | 'credito'>('contado');
  protected readonly lineas = signal<LineaCarrito[]>([]);
  protected readonly cliente = signal<ClienteResumen | null>(null);
  protected readonly pagos = signal<PagoCarrito[]>([{ metodoPago: 'efectivo', valor: 0, referencia: '' }]);

  protected readonly buscarProducto = new FormControl<string | Producto>('', { nonNullable: true });
  protected readonly buscarCliente = new FormControl<string | ClienteResumen>('', { nonNullable: true });
  protected readonly descuentoGeneral = new FormControl(0, { nonNullable: true, validators: Validators.min(0) });
  protected readonly recibido = new FormControl<number | null>(null);
  protected readonly notas = new FormControl('', { nonNullable: true });
  protected readonly credito = inject(FormBuilder).group({
    cuotaInicial: [0, Validators.min(0)],
    metodoInicial: ['efectivo' as MetodoPago],
    numeroCuotas: [3, [Validators.required, Validators.min(1), Validators.max(60)]],
    frecuencia: ['mensual'],
    primerVencimiento: [sumarDias(hoy(), 30), Validators.required],
  });

  private readonly textoProducto = this.texto(this.buscarProducto);
  private readonly textoCliente = this.texto(this.buscarCliente);
  private readonly valorDescuento = toSignal(this.descuentoGeneral.valueChanges, { initialValue: 0 });
  private readonly valorRecibido = toSignal(this.recibido.valueChanges, { initialValue: null });
  private readonly valoresCredito = toSignal(this.credito.valueChanges.pipe(startWith(this.credito.value), debounceTime(400)), {
    initialValue: this.credito.value,
  });

  protected readonly encontrados = rxResource({
    params: () => this.textoProducto(),
    stream: ({ params }) =>
      params.length < 2
        ? of([] as Producto[])
        : this.http.get<Producto[]>(api('/api/v1/productos/buscar'), { params: new HttpParams().set('q', params).set('limite', 10) }),
  });

  protected readonly clientes = rxResource({
    params: () => this.textoCliente(),
    stream: ({ params }) =>
      params.length < 2
        ? of([] as ClienteResumen[])
        : this.http
            .get<Pagina<ClienteResumen>>(api('/api/v1/clientes'), { params: new HttpParams().set('q', params).set('tamano', 8) })
            .pipe(map(p => p.items)),
  });

  protected readonly subtotal = computed(() => this.lineas().reduce((s, l) => s + (l.producto.precioVenta ?? 0) * l.cantidad, 0));
  protected readonly descuentos = computed(
    () => this.lineas().reduce((s, l) => s + l.descuento, 0) + (Number(this.valorDescuento()) || 0),
  );
  protected readonly total = computed(() => Math.max(0, this.subtotal() - this.descuentos()));
  /** El primer pago toma lo que falta para el total: los demás se escriben a mano. */
  protected readonly valorPago = (i: number) =>
    i === 0 ? this.total() - this.pagos().slice(1).reduce((s, p) => s + p.valor, 0) : this.pagos()[i].valor;
  protected readonly efectivoACobrar = computed(() =>
    this.pagos().reduce((s, p, i) => s + (p.metodoPago === 'efectivo' ? this.valorPago(i) : 0), 0),
  );
  protected readonly cambio = computed(() => (Number(this.valorRecibido()) || 0) - this.efectivoACobrar());

  protected readonly plan = rxResource({
    params: () => {
      const v = this.valoresCredito();
      const capital = this.total() - (Number(v.cuotaInicial) || 0);
      if (this.tipo() !== 'credito' || capital <= 0 || !v.primerVencimiento || !v.numeroCuotas || v.numeroCuotas < 1) return undefined;
      return {
        capital,
        numeroCuotas: Number(v.numeroCuotas),
        frecuencia: v.frecuencia,
        fechaPrimerVencimiento: fechaIso(new Date(v.primerVencimiento)),
      };
    },
    stream: ({ params }) => this.http.post<PlanCredito>(api('/api/v1/cartera/simulacion'), params),
  });
  protected readonly errorPlan = computed(() => (this.plan.error() ? mensajeError(this.plan.error()) : ''));

  /** Lo que impide registrar, dicho en palabras; null si todo está bien. */
  protected readonly problema = computed(() => {
    if (this.lineas().length === 0) return null;
    if (this.lineas().some(l => l.cantidad <= 0)) return 'Hay cantidades en cero.';
    if (this.descuentos() > this.subtotal()) return 'El descuento es mayor que la venta.';
    if (this.tipo() === 'contado') {
      if (this.valorPago(0) < 0) return 'Los pagos suman más que el total.';
    } else {
      if (!this.cliente()) return 'La venta a crédito necesita un cliente.';
      if ((Number(this.valoresCredito().cuotaInicial) || 0) >= this.total()) return 'La cuota inicial cubre todo: regístrela de contado.';
    }
    return null;
  });

  constructor() {
    if (this.sesion.tiene('caja.operar')) {
      this.http.get(api('/api/v1/caja/sesiones/actual')).subscribe({
        next: () => this.cajaAbierta.set(true),
        error: e => this.cajaAbierta.set(codigoError(e) === 'caja.sin_sesion' ? false : null),
      });
    }
  }

  private texto(control: FormControl<string | object>) {
    return toSignal(
      control.valueChanges.pipe(
        map(v => (typeof v === 'string' ? v.trim() : '')),
        debounceTime(250),
        distinctUntilChanged(),
      ),
      { initialValue: '' },
    );
  }

  protected vendible(p: Producto): boolean {
    return p.estado === 'activo' && p.precioVenta !== null;
  }

  protected subtotalLinea(l: LineaCarrito): number {
    return (l.producto.precioVenta ?? 0) * l.cantidad - l.descuento;
  }

  protected agregar(e: MatAutocompleteSelectedEvent): void {
    const p = e.option.value as Producto;
    this.lineas.update(ls => {
      const i = ls.findIndex(l => l.producto.id === p.id);
      if (i < 0) return [...ls, { producto: p, cantidad: 1, descuento: 0 }];
      return ls.map((l, j) => (j === i ? { ...l, cantidad: l.cantidad + 1 } : l));
    });
    this.buscarProducto.setValue('');
  }

  protected cambiar(i: number, campo: 'cantidad' | 'descuento', e: Event): void {
    const valor = Math.max(0, Number((e.target as HTMLInputElement).value) || 0);
    this.lineas.update(ls => ls.map((l, j) => (j === i ? { ...l, [campo]: valor } : l)));
  }

  protected quitar(i: number): void {
    this.lineas.update(ls => ls.filter((_, j) => j !== i));
  }

  protected cambiarTipo(tipo: 'contado' | 'credito'): void {
    this.tipo.set(tipo);
  }

  protected elegirCliente(e: MatAutocompleteSelectedEvent): void {
    this.cliente.set(e.option.value as ClienteResumen);
    this.buscarCliente.setValue('');
  }

  protected async nuevoCliente(): Promise<void> {
    const c = await firstValueFrom(this.dialogo.open<DialogoCliente, unknown, ClienteResumen>(DialogoCliente).afterClosed());
    if (c) this.cliente.set(c);
  }

  protected agregarPago(): void {
    const metodo = this.pagos().some(p => p.metodoPago === 'transferencia') ? 'nequi' : 'transferencia';
    this.pagos.update(ps => [...ps, { metodoPago: metodo, valor: 0, referencia: '' }]);
  }

  protected quitarPago(i: number): void {
    this.pagos.update(ps => ps.filter((_, j) => j !== i));
  }

  protected cambiarPago(i: number, campo: keyof PagoCarrito, valor: string): void {
    const v = campo === 'valor' ? Math.max(0, Number(valor) || 0) : valor;
    this.pagos.update(ps => ps.map((p, j) => (j === i ? { ...p, [campo]: v } : p)));
  }

  protected async registrar(): Promise<void> {
    if (this.lineas().length === 0) {
      this.avisos.ok('Agregue al menos un producto.');
      return;
    }
    if (this.problema()) return;
    const credito = this.tipo() === 'credito' ? this.credito.getRawValue() : null;
    const cuotaInicial = Number(credito?.cuotaInicial) || 0;
    const cuerpo = {
      tipo: this.tipo(),
      clienteId: this.cliente()?.id ?? null,
      lineas: this.lineas().map(l => ({ productoId: l.producto.id, cantidad: l.cantidad, descuento: l.descuento || null })),
      descuentoGeneral: Number(this.descuentoGeneral.value) || null,
      pagos: credito
        ? cuotaInicial > 0 ? [{ metodoPago: credito.metodoInicial, valor: cuotaInicial, referencia: null }] : []
        : this.pagos()
            .map((p, i) => ({ metodoPago: p.metodoPago, valor: this.valorPago(i), referencia: p.referencia || null }))
            .filter(p => p.valor > 0),
      notas: this.notas.value.trim() || null,
      credito: credito
        ? {
            numeroCuotas: Number(credito.numeroCuotas),
            frecuencia: credito.frecuencia,
            fechaPrimerVencimiento: fechaIso(new Date(credito.primerVencimiento!)),
          }
        : null,
    };
    this.guardando.set(true);
    try {
      const r = await firstValueFrom(this.http.post<Venta>(api('/api/v1/ventas'), cuerpo, { observe: 'response' }));
      if (r.status === 202) {
        this.avisos.ok('Es el primer crédito del cliente: quedó esperando la aprobación del Dueño.');
        this.limpiar();
      } else {
        this.avisos.ok(`Venta ${r.body!.numero} registrada.`);
        await this.router.navigate(['/ventas', r.body!.id]);
      }
    } catch (e) {
      if (codigoError(e) === 'caja.sin_sesion') this.cajaAbierta.set(false);
      this.avisos.error(e);
    } finally {
      this.guardando.set(false);
    }
  }

  private limpiar(): void {
    this.lineas.set([]);
    this.cliente.set(null);
    this.pagos.set([{ metodoPago: 'efectivo', valor: 0, referencia: '' }]);
    this.descuentoGeneral.setValue(0);
    this.recibido.setValue(null);
    this.notas.setValue('');
  }
}
