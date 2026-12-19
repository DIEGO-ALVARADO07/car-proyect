import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Cargo, ComprobanteAbono, Credito, Gestion } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { CANALES_GESTION, ESTADOS_CREDITO, ESTADOS_CUOTA, FRECUENCIAS, RESULTADOS_GESTION, metodoPago, texto } from '../../core/textos';
import { DatosTexto, DialogoTexto } from '../ventas/dialogos-venta';
import { RecordatoriosCredito } from './recordatorios';
import { DatosAbono, DialogoAbono, DialogoComprobante, DialogoGestion, ResultadoAbono, ResultadoGestion } from './dialogos';

/** RF-CAR-06 a 09, 25, 26: el crédito con su plan, abonos, gestiones de cobro y recargos por mora. */
@Component({
  selector: 'app-detalle-credito',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatCardModule, MatIconModule, MatProgressBarModule, MatTooltipModule, RecordatoriosCredito],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/cartera" aria-label="Volver a la cartera"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Crédito {{ credito.value()?.ventaNumero }}</h1>
    </div>
    @if (credito.isLoading() && !credito.value()) { <mat-progress-bar mode="indeterminate" /> }
    @if (credito.error()) { <p class="negativo">{{ error(credito.error()) }}</p> }

    @if (credito.value(); as c) {
      <p class="cliente">
        <a [routerLink]="['/clientes', c.cliente.id]">{{ c.cliente.nombre }}</a> · {{ c.cliente.tipoDocumento.toUpperCase() }} {{ c.cliente.numeroDocumento }}
        @if (c.cliente.telefono) { · <a [href]="'tel:' + c.cliente.telefono">{{ c.cliente.telefono }}</a> }
        · venta <a [routerLink]="['/ventas', c.ventaId]">{{ c.ventaNumero }}</a> · responsable {{ c.responsableNombre }}
      </p>

      <div class="acciones">
        @if (activo() && sesion.tiene('cartera.abonar')) {
          <button mat-flat-button (click)="abonar(c)"><mat-icon>payments</mat-icon> Registrar abono</button>
          <button mat-stroked-button (click)="gestionar(c)"><mat-icon>support_agent</mat-icon> Registrar gestión</button>
        }
      </div>

      <div class="tarjetas">
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Saldo</div>
          <div class="valor">{{ c.saldo | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
          <small>de {{ c.valorTotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</small>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Vencido</div>
          <div class="valor" [class.negativo]="vencido() > 0">{{ vencido() | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</div>
          <small>{{ c.diasMora > 0 ? c.diasMora + ' días de mora' : 'Sin mora' }}</small>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Estado</div>
          <div class="valor">{{ estados[c.estado] }}</div>
          <small>{{ c.numeroCuotas }} cuotas · {{ frecuencias[c.frecuencia] ?? c.frecuencia }}</small>
        </mat-card-content></mat-card>
        <mat-card appearance="outlined"><mat-card-content>
          <div class="etiqueta">Interés</div>
          <div class="valor">{{ c.tasaInteresMensualPct | number: '1.0-2' }}% mes</div>
          <small>{{ c.interesTotal | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} · inicial {{ c.cuotaInicial | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</small>
        </mat-card-content></mat-card>
      </div>

      <h2 class="subtitulo">Cuotas</h2>
      <div class="tabla-ancha">
        <table class="tabla">
          <thead><tr><th>#</th><th>Vence</th><th class="numero">Valor</th><th class="numero">Recargos</th><th class="numero">Pagado</th><th class="numero">Pendiente</th><th>Estado</th></tr></thead>
          <tbody>
            @for (q of c.cuotas; track q.numero) {
              <tr [class.vencida]="q.estado === 'vencida'">
                <td>{{ q.numero }}</td>
                <td>{{ q.fechaVencimiento | date: 'mediumDate' }}</td>
                <td class="numero">{{ q.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                <td class="numero">{{ q.recargos ? (q.recargos | currency: 'COP' : 'symbol-narrow' : '1.0-0') : '—' }}</td>
                <td class="numero">{{ q.pagado | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                <td class="numero">{{ q.pendiente | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td>
                <td>{{ estadosCuota[q.estado] }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>

      <div class="columnas">
        <section>
          <h2 class="subtitulo">Abonos</h2>
          @for (a of c.abonos; track a.id) {
            <div class="item" [class.anulado]="a.estado === 'anulado'">
              <div>
                <strong>{{ a.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong> · {{ metodo(a.metodoPago) }} @if (a.referencia) { ({{ a.referencia }}) }
                <br /><small>{{ a.numero }} · {{ a.fecha | date: 'medium' }} · {{ a.registradoPorNombre }}</small>
                @if (a.notas) { <br /><small>{{ a.notas }}</small> }
              </div>
              <button mat-icon-button (click)="comprobante(a.id)" matTooltip="Comprobante" aria-label="Ver el comprobante"><mat-icon>receipt</mat-icon></button>
            </div>
          } @empty { <p class="vacio">Sin abonos.</p> }
        </section>

        <section>
          <h2 class="subtitulo">Gestiones de cobro</h2>
          @for (g of gestiones(); track g.id) {
            <div class="item">
              <div>
                <strong>{{ resultado(g.resultado) }}</strong> · {{ canal(g.canal) }}
                @if (g.fechaPromesaPago) { · promete pagar el {{ g.fechaPromesaPago | date: 'mediumDate' }} @if (g.valorPromesa) { {{ g.valorPromesa | currency: 'COP' : 'symbol-narrow' : '1.0-0' }} } }
                <br /><small>{{ g.fecha | date: 'medium' }} · {{ g.automatica ? 'Automática' : g.usuarioNombre }}</small>
                @if (g.nota) { <br /><small>{{ g.nota }}</small> }
              </div>
            </div>
          } @empty { <p class="vacio">Sin gestiones.</p> }
        </section>
      </div>

      <app-recordatorios-credito [creditoId]="c.id" />

      @if ((cargos.value() ?? []).length > 0) {
        <h2 class="subtitulo">Recargos por mora</h2>
        @for (k of cargos.value(); track k.id) {
          <div class="item" [class.anulado]="k.estado === 'condonado'">
            <div>
              <strong>{{ k.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</strong>
              @if (k.cuotaNumero) { · cuota {{ k.cuotaNumero }} } · {{ k.fecha | date: 'mediumDate' }}
              @if (k.estado === 'condonado') { <br /><small>Condonado por {{ k.condonadoPorNombre }}: {{ k.motivo }}</small> }
            </div>
            @if (k.estado === 'aplicado' && activo() && sesion.tiene('cartera.condonar')) {
              <button mat-button (click)="condonar(c, k)">Condonar</button>
            }
          </div>
        }
      }
    }
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; }
    .encabezado h1 { margin: 0; }
    .cliente { color: var(--mat-sys-on-surface-variant); }
    .acciones { display: flex; gap: 8px; flex-wrap: wrap; margin: 16px 0; }
    .subtitulo { font: var(--mat-sys-title-medium); margin: 24px 0 8px; }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; white-space: nowrap; }
    .tabla .numero { text-align: right; font-variant-numeric: tabular-nums; }
    .vencida td { color: var(--mat-sys-error); }
    .columnas { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 24px; }
    .item { display: flex; justify-content: space-between; align-items: center; gap: 8px; padding: 8px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .anulado { opacity: 0.6; text-decoration: line-through; }
    .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class DetalleCredito {
  readonly id = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly estados = ESTADOS_CREDITO;
  protected readonly estadosCuota = ESTADOS_CUOTA;
  protected readonly frecuencias = FRECUENCIAS;
  protected readonly metodo = metodoPago;
  protected readonly canal = (v: string) => texto(CANALES_GESTION, v);
  protected readonly resultado = (v: string) => texto(RESULTADOS_GESTION, v);

  protected readonly credito = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Credito>(api(`/api/v1/cartera/creditos/${params}`)),
  });

  protected readonly cargos = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.http.get<Cargo[]>(api(`/api/v1/cartera/creditos/${params}/cargos`)),
  });

  protected readonly activo = computed(() => ['al_dia', 'vencido'].includes(this.credito.value()?.estado ?? ''));
  protected readonly vencido = computed(() =>
    (this.credito.value()?.cuotas ?? []).filter(q => q.estado === 'vencida').reduce((s, q) => s + q.pendiente, 0),
  );
  /** La más reciente primero. */
  protected readonly gestiones = computed(() => [...(this.credito.value()?.gestiones ?? [])].sort((a, b) => b.fecha.localeCompare(a.fecha)));

  protected async abonar(c: Credito): Promise<void> {
    const r = await firstValueFrom(
      this.dialogo
        .open<DialogoAbono, DatosAbono, ResultadoAbono>(DialogoAbono, { data: { saldo: c.saldo, vencido: this.vencido() } })
        .afterClosed(),
    );
    if (!r) return;
    try {
      const antes = new Set(c.abonos.map(a => a.id));
      const nuevo = await firstValueFrom(this.http.post<Credito>(api(`/api/v1/cartera/creditos/${c.id}/abonos`), r));
      this.credito.set(nuevo);
      this.cargos.reload();
      const abono = nuevo.abonos.find(a => !antes.has(a.id));
      this.avisos.ok(nuevo.estado === 'pagado' ? '¡Crédito pagado por completo!' : 'Abono registrado.');
      if (abono) await this.comprobante(abono.id);
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async comprobante(abonoId: string): Promise<void> {
    try {
      const c = await firstValueFrom(this.http.get<ComprobanteAbono>(api(`/api/v1/cartera/abonos/${abonoId}/comprobante`)));
      this.dialogo.open(DialogoComprobante, { data: c });
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async gestionar(c: Credito): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open<DialogoGestion, unknown, ResultadoGestion>(DialogoGestion).afterClosed());
    if (!r) return;
    try {
      const g = await firstValueFrom(this.http.post<Gestion>(api(`/api/v1/cartera/creditos/${c.id}/gestiones`), r));
      this.credito.set({ ...c, gestiones: [...c.gestiones, g] });
      this.avisos.ok(g.advertencias?.length ? g.advertencias.join(' ') : 'Gestión registrada.');
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async condonar(c: Credito, k: Cargo): Promise<void> {
    const motivo = await firstValueFrom(
      this.dialogo
        .open<DialogoTexto, DatosTexto, string>(DialogoTexto, {
          data: {
            titulo: 'Condonar el recargo',
            mensaje: 'El recargo sale de la cuota y del saldo del cliente. Queda registrado quién lo condonó y por qué.',
            etiqueta: 'Motivo',
            boton: 'Condonar',
          },
        })
        .afterClosed(),
    );
    if (!motivo) return;
    try {
      await firstValueFrom(this.http.post<Cargo>(api(`/api/v1/cartera/creditos/${c.id}/cargos/${k.id}/condonar`), { motivo }));
      this.credito.reload();
      this.cargos.reload();
      this.avisos.ok('Recargo condonado.');
    } catch (e) {
      this.avisos.error(e);
    }
  }
}
