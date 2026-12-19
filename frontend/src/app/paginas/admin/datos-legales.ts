import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatTabsModule } from '@angular/material/tabs';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { fechaIso, hoy } from '../../core/fechas';
import { FestivosAnio, TasaUsura, ValorUvt } from '../../core/modelos';

/** RF-PLT-15, 16, RF-CAR-22: los datos legales que usa toda la plataforma. */
@Component({
  selector: 'app-datos-legales',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, CurrencyPipe, DatePipe, DecimalPipe, MatButtonModule, MatCardModule, MatDatepickerModule, MatFormFieldModule,
    MatIconModule, MatInputModule, MatTabsModule,
  ],
  template: `
    <h1 class="titulo-pagina">Datos legales</h1>
    <mat-tab-group animationDuration="0ms">
      <mat-tab label="Tasa de usura">
        <div class="pestana">
          <p class="nota">Tope legal del interés (efectivo anual) que certifica la Superintendencia Financiera. Sin una tasa vigente, ninguna empresa puede cobrar interés.</p>
          <mat-card appearance="outlined">
            <mat-card-content>
              <form [formGroup]="usura" class="fila" (ngSubmit)="guardarUsura()">
                <mat-form-field>
                  <mat-label>Vigente desde</mat-label>
                  <input matInput [matDatepicker]="desde" formControlName="desde" required />
                  <mat-datepicker-toggle matIconSuffix [for]="desde" /><mat-datepicker #desde />
                </mat-form-field>
                <mat-form-field>
                  <mat-label>Hasta</mat-label>
                  <input matInput [matDatepicker]="hasta" formControlName="hasta" required />
                  <mat-datepicker-toggle matIconSuffix [for]="hasta" /><mat-datepicker #hasta />
                </mat-form-field>
                <mat-form-field>
                  <mat-label>Tasa efectiva anual (%)</mat-label>
                  <input matInput type="number" min="0" step="0.01" formControlName="tasa" required />
                </mat-form-field>
                <mat-form-field class="crece">
                  <mat-label>Fuente (opcional)</mat-label>
                  <input matInput formControlName="fuente" placeholder="Ej.: Resolución 1234 de 2026" />
                </mat-form-field>
                <button mat-flat-button type="submit" [disabled]="usura.invalid || ocupado()">Guardar</button>
              </form>
            </mat-card-content>
          </mat-card>
          <table class="tabla">
            <thead><tr><th>Vigencia</th><th class="numero">E.A.</th><th class="numero">Mensual equivalente</th><th>Fuente</th></tr></thead>
            <tbody>
              @for (t of tasas.value() ?? []; track t.vigenciaDesde) {
                <tr [class.vigente]="esVigente(t)">
                  <td>{{ t.vigenciaDesde | date: 'mediumDate' }} – {{ t.vigenciaHasta | date: 'mediumDate' }} @if (esVigente(t)) { <strong>· vigente</strong> }</td>
                  <td class="numero">{{ t.tasaEfectivaAnualPct | number: '1.2-2' }}%</td>
                  <td class="numero">{{ t.tasaMensualEquivalentePct | number: '1.2-4' }}%</td>
                  <td>{{ t.fuente }}</td>
                </tr>
              } @empty { <tr><td colspan="4" class="vacio">No hay tasas cargadas.</td></tr> }
            </tbody>
          </table>
        </div>
      </mat-tab>

      <mat-tab label="UVT">
        <div class="pestana">
          <p class="nota">Con la UVT se calcula el tope para exigir factura electrónica (5 UVT).</p>
          <mat-card appearance="outlined">
            <mat-card-content>
              <form [formGroup]="uvt" class="fila" (ngSubmit)="guardarUvt()">
                <mat-form-field><mat-label>Año</mat-label><input matInput type="number" min="2020" formControlName="anio" required /></mat-form-field>
                <mat-form-field><mat-label>Valor de la UVT</mat-label><input matInput type="number" min="1" formControlName="valor" required /></mat-form-field>
                <button mat-flat-button type="submit" [disabled]="uvt.invalid || ocupado()">Guardar</button>
              </form>
            </mat-card-content>
          </mat-card>
          <table class="tabla">
            <thead><tr><th>Año</th><th class="numero">UVT</th><th class="numero">Tope de factura electrónica</th></tr></thead>
            <tbody>
              @for (u of uvts.value() ?? []; track u.anio) {
                <tr><td>{{ u.anio }}</td><td class="numero">{{ u.valor | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td><td class="numero">{{ u.topeFacturaElectronica | currency: 'COP' : 'symbol-narrow' : '1.0-0' }}</td></tr>
              } @empty { <tr><td colspan="3" class="vacio">No hay valores cargados.</td></tr> }
            </tbody>
          </table>
        </div>
      </mat-tab>

      <mat-tab label="Festivos">
        <div class="pestana">
          <p class="nota">Sirven para no enviar recordatorios de cobro en festivos (Ley 2300). Si no se cargan, se usan los calculados por la Ley Emiliani.</p>
          <div class="fila">
            <button mat-icon-button (click)="anio.set(anio() - 1)" aria-label="Año anterior"><mat-icon>chevron_left</mat-icon></button>
            <strong class="anio">{{ anio() }}</strong>
            <button mat-icon-button (click)="anio.set(anio() + 1)" aria-label="Año siguiente"><mat-icon>chevron_right</mat-icon></button>
            @if (festivos.value(); as f) {
              <span class="crece">{{ f.cargados ? 'Cargados por el Super Admin' : 'Calculados (sin cargar)' }}</span>
              <button mat-stroked-button (click)="guardarFestivos(true)" [disabled]="ocupado()">Guardar los calculados</button>
              <button mat-flat-button (click)="guardarFestivos(false)" [disabled]="ocupado() || !cambiados()">Guardar los cambios</button>
            }
          </div>
          <table class="tabla">
            <thead><tr><th>Fecha</th><th>Festivo</th><th></th></tr></thead>
            <tbody>
              @for (f of lista(); track f.fecha; let i = $index) {
                <tr><td>{{ f.fecha | date: 'EEEE d MMM' }}</td><td>{{ f.nombre }}</td>
                  <td><button mat-icon-button (click)="quitar(i)" aria-label="Quitar el festivo"><mat-icon>delete</mat-icon></button></td></tr>
              }
            </tbody>
          </table>
          <form [formGroup]="festivo" class="fila agregar" (ngSubmit)="agregar()">
            <mat-form-field>
              <mat-label>Fecha</mat-label>
              <input matInput [matDatepicker]="dia" formControlName="fecha" required />
              <mat-datepicker-toggle matIconSuffix [for]="dia" /><mat-datepicker #dia />
            </mat-form-field>
            <mat-form-field class="crece"><mat-label>Nombre</mat-label><input matInput formControlName="nombre" required /></mat-form-field>
            <button mat-stroked-button type="submit" [disabled]="festivo.invalid">Agregar</button>
          </form>
        </div>
      </mat-tab>
    </mat-tab-group>
  `,
  styles: `
    .pestana { padding: 16px 0; max-width: 960px; }
    .nota { color: var(--mat-sys-on-surface-variant); }
    .fila { display: flex; gap: 12px; align-items: center; flex-wrap: wrap; }
    .crece { flex: 1 1 200px; }
    .anio { font: var(--mat-sys-title-medium); }
    .agregar { margin-top: 12px; }
    .tabla { width: 100%; border-collapse: collapse; margin-top: 16px; }
    .tabla th, .tabla td { padding: 6px 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .tabla .numero { text-align: right; }
    .tabla td:first-child::first-letter { text-transform: uppercase; }
    .vigente td { background: color-mix(in srgb, var(--mat-sys-primary-container) 40%, transparent); }
    .vacio { text-align: center; color: var(--mat-sys-on-surface-variant); padding: 16px; }
  `,
})
export class DatosLegales {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  private readonly fb = inject(FormBuilder);
  protected readonly ocupado = signal(false);
  protected readonly anio = signal(hoy().getFullYear());
  protected readonly lista = signal<{ fecha: string; nombre: string }[]>([]);
  protected readonly cambiados = signal(false);
  private readonly hoyIso = fechaIso(hoy());

  protected readonly tasas = rxResource({ stream: () => this.http.get<TasaUsura[]>(api('/api/v1/admin/tasas-usura')) });
  protected readonly uvts = rxResource({ stream: () => this.http.get<ValorUvt[]>(api('/api/v1/admin/uvt')) });
  protected readonly festivos = rxResource({
    params: () => this.anio(),
    stream: ({ params }) => this.http.get<FestivosAnio>(api(`/api/v1/admin/festivos/${params}`)),
  });

  protected readonly usura = this.fb.group({
    desde: [null as Date | null, Validators.required],
    hasta: [null as Date | null, Validators.required],
    tasa: [null as number | null, [Validators.required, Validators.min(0)]],
    fuente: [''],
  });
  protected readonly uvt = this.fb.group({
    anio: [hoy().getFullYear() + 1, [Validators.required, Validators.min(2020)]],
    valor: [null as number | null, [Validators.required, Validators.min(1)]],
  });
  protected readonly festivo = this.fb.group({
    fecha: [null as Date | null, Validators.required],
    nombre: ['', Validators.required],
  });

  constructor() {
    effect(() => {
      const f = this.festivos.value();
      if (!f) return;
      this.lista.set([...f.festivos].sort((a, b) => a.fecha.localeCompare(b.fecha)));
      this.cambiados.set(false);
    });
  }

  protected esVigente(t: TasaUsura): boolean {
    return t.vigenciaDesde <= this.hoyIso && this.hoyIso <= t.vigenciaHasta;
  }

  private async hacer(accion: () => Promise<unknown>, mensaje: string, recargar: () => void): Promise<void> {
    this.ocupado.set(true);
    try {
      await accion();
      this.avisos.ok(mensaje);
      recargar();
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected guardarUsura(): Promise<void> {
    const v = this.usura.getRawValue();
    return this.hacer(
      () =>
        firstValueFrom(
          this.http.put(api(`/api/v1/admin/tasas-usura/${fechaIso(new Date(v.desde!))}`), {
            vigenciaHasta: fechaIso(new Date(v.hasta!)),
            tasaEfectivaAnualPct: Number(v.tasa),
            fuente: v.fuente?.trim() || null,
          }),
        ),
      'Tasa de usura guardada.',
      () => {
        this.tasas.reload();
        this.usura.reset();
      },
    );
  }

  protected guardarUvt(): Promise<void> {
    const v = this.uvt.getRawValue();
    return this.hacer(
      () => firstValueFrom(this.http.put(api(`/api/v1/admin/uvt/${v.anio}`), { valor: Number(v.valor) })),
      'UVT guardada.',
      () => this.uvts.reload(),
    );
  }

  protected quitar(i: number): void {
    this.lista.update(l => l.filter((_, j) => j !== i));
    this.cambiados.set(true);
  }

  protected agregar(): void {
    const v = this.festivo.getRawValue();
    const fecha = fechaIso(new Date(v.fecha!));
    if (!fecha.startsWith(String(this.anio()))) {
      this.avisos.ok(`La fecha debe ser de ${this.anio()}.`);
      return;
    }
    this.lista.update(l => [...l.filter(f => f.fecha !== fecha), { fecha, nombre: v.nombre!.trim() }].sort((a, b) => a.fecha.localeCompare(b.fecha)));
    this.cambiados.set(true);
    this.festivo.reset();
  }

  /** Sin lista, la API guarda los calculados por la Ley Emiliani. */
  protected guardarFestivos(calculados: boolean): Promise<void> {
    return this.hacer(
      () => firstValueFrom(this.http.put(api(`/api/v1/admin/festivos/${this.anio()}`), calculados ? {} : { festivos: this.lista() })),
      'Festivos guardados.',
      () => this.festivos.reload(),
    );
  }

  protected readonly error = mensajeError;
}
