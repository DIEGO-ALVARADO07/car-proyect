import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { ConfiguracionAvisos, EnvioNotificacion, Pagina, ReglaNotificacion } from '../../core/modelos';
import { DESTINATARIOS, ESTADOS_ENVIO } from '../../core/textos';

const PARAMETROS: Record<string, { texto: string; ayuda: string; opciones?: { valor: string; texto: string }[] }> = {
  horas_agrupacion: { texto: 'Agrupar cada (horas)', ayuda: 'Un solo aviso con todos los productos bajos en ese lapso (1 a 168)' },
  umbral_margen_pct: { texto: 'Margen mínimo (%)', ayuda: 'Avisa si el día cierra con un margen por debajo' },
  frecuencia: {
    texto: 'Frecuencia',
    ayuda: '',
    opciones: [
      { valor: 'semanal', texto: 'Cada semana' },
      { valor: 'mensual', texto: 'Cada mes' },
      { valor: 'ambas', texto: 'Semanal y mensual' },
    ],
  },
};

/** Lo que usa la API cuando la empresa no ha guardado el parámetro: así se puede ver y cambiar desde el principio. */
const PARAMETROS_POR_DEFECTO: Record<string, Record<string, string>> = {
  STOCK_BAJO: { horas_agrupacion: '12' },
  DIA_SIN_GANANCIA: { umbral_margen_pct: '0' },
  RESUMEN_PERIODICO: { frecuencia: 'semanal' },
};

function conDefectos(r: ReglaNotificacion): ReglaNotificacion {
  return { ...r, parametros: { ...(PARAMETROS_POR_DEFECTO[r.evento] ?? {}), ...r.parametros } };
}

/** RF-NOT-04, 06: qué eventos avisan, a quién y por qué canal, y el consumo de WhatsApp del mes. */
@Component({
  selector: 'app-avisos-empresa',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DecimalPipe, MatButtonModule, MatCardModule, MatCheckboxModule, MatFormFieldModule, MatInputModule, MatProgressBarModule, MatSelectModule, MatSlideToggleModule],
  template: `
    @if (configuracion.value()?.whatsapp; as u) {
      <mat-card appearance="outlined" class="uso">
        <mat-card-content>
          <strong>WhatsApp este mes:</strong> {{ u.mensajesEnviados }} @if (u.tope !== null) { de {{ u.tope }} } mensajes
          · costo aproximado US$ {{ u.costoUsd | number: '1.2-2' }}
          @if (u.tope !== null) { <mat-progress-bar mode="determinate" [value]="(u.mensajesEnviados / u.tope) * 100" /> }
        </mat-card-content>
      </mat-card>
    }
    <p class="nota">La campanita siempre muestra los avisos activos. Push llega al celular de quien tenga la app; WhatsApp solo está en los avisos de pagos, el día sin ganancia y el resumen, porque cuesta. Cada persona puede apagar los suyos en Mi cuenta.</p>
    @if (configuracion.isLoading() && !editables().length) { <mat-progress-bar mode="indeterminate" /> }
    @if (configuracion.error()) { <p class="negativo">{{ error(configuracion.error()) }}</p> }
    <div class="tabla-ancha">
      <table class="tabla">
        <thead><tr><th>Aviso</th><th>A quién</th><th class="centro">Activo</th><th class="centro">Push</th><th class="centro">WhatsApp</th><th>Ajuste</th></tr></thead>
        <tbody>
          @for (r of editables(); track r.evento; let i = $index) {
            <tr [class.apagada]="!r.activa">
              <td><strong>{{ r.nombre }}</strong>@if (r.descripcion) { <br /><small>{{ r.descripcion }}</small> }</td>
              <td>{{ destinatarios[r.destinatario] ?? r.destinatario }}</td>
              <td class="centro"><mat-slide-toggle [checked]="r.activa" (change)="cambiar(i, { activa: $event.checked })" [aria-label]="'Activo: ' + r.nombre" /></td>
              <td class="centro"><mat-checkbox [checked]="r.canalPush" [disabled]="!r.activa" (change)="cambiar(i, { canalPush: $event.checked })" [aria-label]="'Push: ' + r.nombre" /></td>
              <td class="centro">
                @if (r.admiteWhatsapp) {
                  <mat-checkbox [checked]="r.canalWhatsapp" [disabled]="!r.activa" (change)="cambiar(i, { canalWhatsapp: $event.checked })" [aria-label]="'WhatsApp: ' + r.nombre" />
                }
              </td>
              <td class="parametros">
                @for (p of claves(r); track p) {
                  @if (parametros[p]?.opciones; as opciones) {
                    <mat-form-field subscriptSizing="dynamic">
                      <mat-label>{{ parametros[p].texto }}</mat-label>
                      <mat-select [value]="r.parametros[p]" (selectionChange)="parametro(i, p, $event.value)">
                        @for (o of opciones; track o.valor) { <mat-option [value]="o.valor">{{ o.texto }}</mat-option> }
                      </mat-select>
                    </mat-form-field>
                  } @else {
                    <mat-form-field subscriptSizing="dynamic">
                      <mat-label>{{ parametros[p]?.texto ?? p }}</mat-label>
                      <input matInput type="number" min="0" [value]="r.parametros[p]" (change)="parametro(i, p, $any($event.target).value)" />
                    </mat-form-field>
                    @if (parametros[p]?.ayuda) { <small class="ayuda">{{ parametros[p].ayuda }}</small> }
                  }
                }
              </td>
            </tr>
          }
        </tbody>
      </table>
    </div>
    <button mat-flat-button class="guardar" (click)="guardar()" [disabled]="cambiadas().length === 0 || ocupado()">
      Guardar {{ cambiadas().length ? '(' + cambiadas().length + ' cambios)' : '' }}
    </button>
  `,
  styles: `
    .uso { margin-bottom: 12px; }
    .uso mat-progress-bar { margin-top: 8px; }
    .nota { color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-small); }
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; vertical-align: middle; }
    .centro { text-align: center !important; }
    .apagada td:not(:nth-child(3)) { opacity: 0.5; }
    .parametros mat-form-field { width: 170px; }
    .ayuda { display: block; max-width: 200px; }
    small { color: var(--mat-sys-on-surface-variant); }
    .guardar { margin-top: 16px; }
  `,
})
export class AvisosEmpresa {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  protected readonly error = mensajeError;
  protected readonly destinatarios = DESTINATARIOS;
  protected readonly parametros = PARAMETROS;
  protected readonly ocupado = signal(false);
  protected readonly editables = signal<ReglaNotificacion[]>([]);

  protected readonly configuracion = rxResource({ stream: () => this.http.get<ConfiguracionAvisos>(api('/api/v1/notificaciones/reglas')) });

  /** Las reglas que cambiaron frente a lo guardado. */
  protected readonly cambiadas = computed(() => {
    const originales = new Map((this.configuracion.value()?.reglas ?? []).map(r => [r.evento, JSON.stringify(conDefectos(r))]));
    return this.editables().filter(r => originales.get(r.evento) !== JSON.stringify(r));
  });

  constructor() {
    effect(() => {
      const r = this.configuracion.value()?.reglas;
      if (r) this.editables.set(r.map(conDefectos));
    });
  }

  protected claves(r: ReglaNotificacion): string[] {
    return Object.keys(r.parametros);
  }

  protected cambiar(i: number, cambio: Partial<ReglaNotificacion>): void {
    this.editables.update(rs => rs.map((r, j) => (j === i ? { ...r, ...cambio } : r)));
  }

  protected parametro(i: number, clave: string, valor: string): void {
    this.editables.update(rs => rs.map((r, j) => (j === i ? { ...r, parametros: { ...r.parametros, [clave]: String(valor) } } : r)));
  }

  protected async guardar(): Promise<void> {
    this.ocupado.set(true);
    try {
      const reglas = await firstValueFrom(
        this.http.put<ReglaNotificacion[]>(
          api('/api/v1/notificaciones/reglas'),
          this.cambiadas().map(r => ({
            evento: r.evento, activa: r.activa, canalInapp: r.canalInapp, canalPush: r.canalPush, canalWhatsapp: r.canalWhatsapp, parametros: r.parametros,
          })),
        ),
      );
      this.avisos.ok('Avisos guardados.');
      this.configuracion.update(c => c && { ...c, reglas });
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }
}

/** RF-NOT-07: cada envío por push o WhatsApp con su estado, intentos, error y costo. */
@Component({
  selector: 'app-envios',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DecimalPipe, MatFormFieldModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule],
  template: `
    <div class="fila-filtros">
      <mat-form-field>
        <mat-label>Canal</mat-label>
        <mat-select [value]="canal()" (selectionChange)="canal.set($event.value); pagina.set(0)">
          <mat-option value="">Todos</mat-option>
          <mat-option value="push">Push</mat-option>
          <mat-option value="whatsapp">WhatsApp</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>Estado</mat-label>
        <mat-select [value]="estado()" (selectionChange)="estado.set($event.value); pagina.set(0)">
          <mat-option value="">Todos</mat-option>
          @for (e of estados; track e[0]) { <mat-option [value]="e[0]">{{ e[1] }}</mat-option> }
        </mat-select>
      </mat-form-field>
    </div>
    @if (envios.isLoading()) { <mat-progress-bar mode="indeterminate" /> }
    @if (envios.error()) { <p class="negativo">{{ error(envios.error()) }}</p> }
    <div class="tabla-ancha">
      <table class="tabla">
        <thead><tr><th>Fecha</th><th>Aviso</th><th>Para</th><th>Canal</th><th>Estado</th><th class="numero">Costo</th></tr></thead>
        <tbody>
          @for (e of envios.value()?.items ?? []; track e.id) {
            <tr>
              <td>{{ e.creadoEn | date: 'd MMM, h:mm a' }}</td>
              <td>{{ e.titulo }}</td>
              <td>{{ e.usuarioNombre }}</td>
              <td>{{ e.canal === 'whatsapp' ? 'WhatsApp' : 'Push' }}</td>
              <td [class.negativo]="e.estado === 'fallido'">
                {{ textos[e.estado] }} @if (e.intentos > 1) { <small>({{ e.intentos }} intentos)</small> }
                @if (e.error) { <br /><small>{{ e.error }}</small> }
              </td>
              <td class="numero">{{ e.costoUsd !== null ? 'US$ ' + (e.costoUsd | number: '1.4-4') : '' }}</td>
            </tr>
          } @empty {
            <tr><td colspan="6" class="vacio">No hay envíos por push ni WhatsApp todavía.</td></tr>
          }
        </tbody>
      </table>
    </div>
    <mat-paginator [length]="envios.value()?.total ?? 0" [pageIndex]="pagina()" [pageSize]="20" [hidePageSize]="true" (page)="paginar($event)" />
  `,
  styles: `
    .tabla { width: 100%; border-collapse: collapse; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; white-space: nowrap; }
    .tabla td:first-child { white-space: nowrap; }
    small { color: var(--mat-sys-on-surface-variant); }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 16px; }
  `,
})
export class Envios {
  private readonly http = inject(HttpClient);
  protected readonly error = mensajeError;
  protected readonly textos = ESTADOS_ENVIO;
  protected readonly estados = Object.entries(ESTADOS_ENVIO);
  protected readonly canal = signal('');
  protected readonly estado = signal('');
  protected readonly pagina = signal(0);

  protected readonly envios = rxResource({
    params: () => ({ canal: this.canal(), estado: this.estado(), pagina: this.pagina() }),
    stream: ({ params }) => {
      let p = new HttpParams().set('pagina', params.pagina + 1).set('tamano', 20);
      if (params.canal) p = p.set('canal', params.canal);
      if (params.estado) p = p.set('estado', params.estado);
      return this.http.get<Pagina<EnvioNotificacion>>(api('/api/v1/notificaciones/envios'), { params: p });
    },
  });

  protected paginar(e: PageEvent): void {
    this.pagina.set(e.pageIndex);
  }
}
