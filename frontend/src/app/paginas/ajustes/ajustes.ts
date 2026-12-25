import { DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTabsModule } from '@angular/material/tabs';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { consulta } from '../../core/consulta';
import { AjustesEmpresa, PoliticaCredito, Sucursal } from '../../core/modelos';
import { Sesion } from '../../core/sesion';
import { AvisosEmpresa, Envios } from './avisos';

/** Crear o editar una sucursal (punto de venta o bodega). */
@Component({
  selector: 'app-dialogo-sucursal',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, MatDialogModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos ? 'Editar sucursal' : 'Sucursal nueva' }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" id="sucursal" class="formulario" (ngSubmit)="guardar()">
        <mat-form-field><mat-label>Nombre</mat-label><input matInput formControlName="nombre" required /></mat-form-field>
        <mat-form-field><mat-label>Dirección</mat-label><input matInput formControlName="direccion" /></mat-form-field>
        <mat-form-field><mat-label>Ciudad</mat-label><input matInput formControlName="ciudad" /></mat-form-field>
        <mat-form-field><mat-label>Teléfono</mat-label><input matInput type="tel" formControlName="telefono" /></mat-form-field>
      </form>
      @if (error()) { <p class="negativo">{{ error() }}</p> }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button form="sucursal" type="submit" [disabled]="form.invalid">Guardar</button>
    </mat-dialog-actions>
  `,
  styles: `.formulario { display: flex; flex-direction: column; gap: 8px; padding-top: 8px; width: min(380px, 76vw); }`,
})
export class DialogoSucursal {
  protected readonly datos = inject<Sucursal | null>(MAT_DIALOG_DATA, { optional: true });
  private readonly http = inject(HttpClient);
  private readonly ref = inject(MatDialogRef<DialogoSucursal, Sucursal>);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    nombre: [this.datos?.nombre ?? '', Validators.required],
    direccion: [this.datos?.direccion ?? ''],
    ciudad: [this.datos?.ciudad ?? ''],
    telefono: [this.datos?.telefono ?? ''],
  });

  protected async guardar(): Promise<void> {
    const v = this.form.getRawValue();
    const cuerpo = { nombre: v.nombre.trim(), direccion: v.direccion.trim() || null, ciudad: v.ciudad.trim() || null, telefono: v.telefono.trim() || null };
    try {
      this.ref.close(
        this.datos
          ? await firstValueFrom(this.http.put<Sucursal>(api(`/api/v1/sucursales/${this.datos.id}`), cuerpo))
          : await firstValueFrom(this.http.post<Sucursal>(api('/api/v1/sucursales'), cuerpo)),
      );
    } catch (e) {
      this.error.set(mensajeError(e));
    }
  }
}

/** Reglas del negocio, sucursales y política de crédito (RF-INV-09, RF-PLT-13, RF-CAR-21, 22). */
@Component({
  selector: 'app-ajustes',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, DecimalPipe, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule, MatSelectModule,
    MatSlideToggleModule, MatTabsModule, AvisosEmpresa, Envios,
  ],
  template: `
    <h1 class="titulo-pagina">Ajustes del negocio</h1>
    @if (ajustes.error()) { <p class="negativo">{{ error(ajustes.error()) }}</p> }
    <mat-tab-group animationDuration="0ms">
      @if (sesion.tiene('empresa.configurar')) {
        <mat-tab label="Reglas">
          <div class="pestana">
            <mat-card appearance="outlined">
              <mat-card-content>
                <mat-slide-toggle [formControl]="stockNegativo">Permitir vender sin stock</mat-slide-toggle>
                <p class="nota">Apagado: la venta se rechaza si no hay unidades. Encendido: se vende y el stock queda en negativo hasta que llegue la mercancía.</p>
                <button mat-flat-button (click)="guardarReglas()" [disabled]="ocupado()">Guardar</button>
              </mat-card-content>
            </mat-card>
          </div>
        </mat-tab>
      }

      @if (sesion.tiene('sucursales.gestionar')) {
        <mat-tab label="Sucursales">
          <div class="pestana">
            <button mat-flat-button (click)="sucursal(null)" class="boton"><mat-icon>add</mat-icon> Sucursal nueva</button>
            @for (s of ajustes.value()?.sucursales; track s.id) {
              <div class="sucursal" [class.inactiva]="!s.activa">
                <div class="crece">
                  <strong>{{ s.nombre }}</strong> @if (s.esPrincipal) { <span class="principal">principal</span> } @if (!s.activa) { · inactiva }
                  <br /><small>{{ [s.direccion, s.ciudad, s.telefono].filter(x => !!x).join(' · ') || 'Sin dirección' }}</small>
                </div>
                <button mat-icon-button (click)="sucursal(s)" aria-label="Editar la sucursal"><mat-icon>edit</mat-icon></button>
                @if (!s.esPrincipal) {
                  <button mat-button (click)="estadoSucursal(s)">{{ s.activa ? 'Inactivar' : 'Reactivar' }}</button>
                }
              </div>
            }
            <p class="nota">El número de sucursales depende del plan. La principal no se puede inactivar.</p>
          </div>
        </mat-tab>
      }

      @if (sesion.tiene('cartera.politicas')) {
        <mat-tab label="Crédito">
          <div class="pestana">
            @if (politica(); as p) {
              @if (p.advertencia) { <p class="aviso">{{ p.advertencia }}</p> }
              <form [formGroup]="credito" class="secciones">
                <mat-card appearance="outlined">
                  <mat-card-header><mat-card-title>Aprobación</mat-card-title></mat-card-header>
                  <mat-card-content class="campos">
                    <mat-slide-toggle formControlName="requiereAprobacionPrimerCredito">El primer crédito de cada cliente lo aprueba el Dueño</mat-slide-toggle>
                    <mat-form-field>
                      <mat-label>Horas para responder la solicitud</mat-label>
                      <input matInput type="number" min="1" formControlName="horasValidezSolicitud" />
                    </mat-form-field>
                    <mat-slide-toggle formControlName="bloquearSiMora">No dar crédito a clientes en mora</mat-slide-toggle>
                  </mat-card-content>
                </mat-card>

                <mat-card appearance="outlined">
                  <mat-card-header><mat-card-title>Intereses</mat-card-title></mat-card-header>
                  <mat-card-content class="campos">
                    <mat-form-field>
                      <mat-label>Tipo de interés</mat-label>
                      <mat-select formControlName="tipoInteres">
                        <mat-option value="ninguno">Sin interés</mat-option>
                        <mat-option value="simple_sobre_saldo">Sobre el saldo (cuota fija)</mat-option>
                        <mat-option value="fijo_sobre_total">Fijo sobre el total</mat-option>
                      </mat-select>
                    </mat-form-field>
                    @if (valores().tipoInteres !== 'ninguno') {
                      <mat-form-field>
                        <mat-label>Tasa mensual (%)</mat-label>
                        <input matInput type="number" min="0" step="0.1" formControlName="tasaInteresMensualPct" />
                        <mat-hint>
                          @if (p.tasaUsuraVigentePct !== null) { Tope legal (usura) hoy: {{ p.tasaUsuraVigentePct | number: '1.0-2' }}% E.A. } @else { No hay tasa de usura cargada para hoy. }
                        </mat-hint>
                      </mat-form-field>
                    }
                  </mat-card-content>
                </mat-card>

                <mat-card appearance="outlined">
                  <mat-card-header><mat-card-title>Recargo por mora</mat-card-title></mat-card-header>
                  <mat-card-content class="campos">
                    <mat-form-field>
                      <mat-label>Recargo</mat-label>
                      <mat-select formControlName="recargoMoraTipo">
                        <mat-option value="ninguno">Sin recargo</mat-option>
                        <mat-option value="valor_fijo">Valor fijo</mat-option>
                        <mat-option value="porcentaje_cuota">Porcentaje de la cuota</mat-option>
                      </mat-select>
                    </mat-form-field>
                    @if (valores().recargoMoraTipo !== 'ninguno') {
                      <mat-form-field>
                        <mat-label>{{ valores().recargoMoraTipo === 'valor_fijo' ? 'Valor (pesos)' : 'Porcentaje (%)' }}</mat-label>
                        <input matInput type="number" min="0" formControlName="recargoMoraValor" />
                      </mat-form-field>
                      <mat-form-field>
                        <mat-label>Se cobra</mat-label>
                        <mat-select formControlName="recargoMoraPeriodicidad">
                          <mat-option value="unico">Una sola vez por cuota</mat-option>
                          <mat-option value="mensual">Cada mes de mora</mat-option>
                        </mat-select>
                      </mat-form-field>
                      <mat-form-field>
                        <mat-label>Días de gracia</mat-label>
                        <input matInput type="number" min="0" formControlName="diasGracia" />
                      </mat-form-field>
                    }
                  </mat-card-content>
                </mat-card>

                <mat-card appearance="outlined">
                  <mat-card-header><mat-card-title>Recordatorios al cliente por WhatsApp</mat-card-title></mat-card-header>
                  <mat-card-content class="campos">
                    <mat-slide-toggle formControlName="recordatorioWhatsappActivo">Enviar recordatorios automáticos</mat-slide-toggle>
                    @if (valores().recordatorioWhatsappActivo) {
                      <mat-form-field>
                        <mat-label>Días antes del vencimiento</mat-label>
                        <input matInput type="number" min="0" formControlName="diasRecordatorioPrevio" />
                      </mat-form-field>
                      <mat-slide-toggle formControlName="recordarDiaVencimiento">También el día que vence</mat-slide-toggle>
                      <mat-form-field>
                        <mat-label>En mora, cada cuántos días (mínimo 7)</mat-label>
                        <input matInput type="number" min="7" formControlName="recordarMoraCadaDias" />
                      </mat-form-field>
                      <p class="nota">Solo a clientes que autorizaron WhatsApp y en el horario de la Ley 2300.</p>
                    }
                  </mat-card-content>
                </mat-card>
              </form>
              <button mat-flat-button (click)="guardarPolitica()" [disabled]="credito.invalid || ocupado()" class="boton">Guardar la política</button>
            }
          </div>
        </mat-tab>
      }
      @if (sesion.tiene('notificaciones.configurar')) {
        <mat-tab label="Avisos">
          <ng-template matTabContent><div class="pestana ancha"><app-avisos-empresa /></div></ng-template>
        </mat-tab>
        <mat-tab label="Envíos">
          <ng-template matTabContent><div class="pestana ancha"><app-envios /></div></ng-template>
        </mat-tab>
      }
    </mat-tab-group>
  `,
  styles: `
    .pestana { padding: 16px 0; max-width: 900px; }
    .pestana.ancha { max-width: 1200px; }
    .nota { color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-small); }
    .boton { margin: 8px 0 16px; }
    .sucursal { display: flex; align-items: center; gap: 8px; padding: 10px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .sucursal.inactiva { opacity: 0.6; }
    .crece { flex: 1; }
    .principal { font: var(--mat-sys-label-small); padding: 2px 8px; border-radius: 8px; background: var(--mat-sys-primary-container); color: var(--mat-sys-on-primary-container); }
    small { color: var(--mat-sys-on-surface-variant); }
    .secciones { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 16px; }
    .campos { display: flex; flex-direction: column; gap: 12px; padding-top: 8px; }
    mat-card-header { margin-bottom: 4px; }
    .aviso { padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-tertiary-container); color: var(--mat-sys-on-tertiary-container); }
  `,
})
export class Ajustes {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);
  protected readonly sesion = inject(Sesion);
  protected readonly error = mensajeError;
  protected readonly ocupado = signal(false);
  protected readonly stockNegativo = new FormControl(false, { nonNullable: true });

  protected readonly ajustes = consulta({
    // Quien solo configura avisos entra a esta pantalla sin ninguna de estas secciones.
    params: () => ['empresa.configurar', 'sucursales.gestionar', 'cartera.politicas'].some(p => this.sesion.tiene(p)) || undefined,
    stream: () => this.http.get<AjustesEmpresa>(api('/api/v1/empresa/ajustes')),
  });
  private readonly configuracion = computed(() => this.ajustes.value()?.configuracion);
  protected readonly politica = computed(() => this.ajustes.value()?.politica);

  protected readonly credito = inject(FormBuilder).nonNullable.group({
    requiereAprobacionPrimerCredito: [true],
    bloquearSiMora: [true],
    horasValidezSolicitud: [24, [Validators.required, Validators.min(1)]],
    tipoInteres: ['ninguno' as PoliticaCredito['tipoInteres']],
    tasaInteresMensualPct: [0, Validators.min(0)],
    recargoMoraTipo: ['ninguno' as PoliticaCredito['recargoMoraTipo']],
    recargoMoraValor: [0, Validators.min(0)],
    recargoMoraPeriodicidad: ['unico' as PoliticaCredito['recargoMoraPeriodicidad']],
    diasGracia: [0, Validators.min(0)],
    recordatorioWhatsappActivo: [false],
    diasRecordatorioPrevio: [2, Validators.min(0)],
    recordarDiaVencimiento: [true],
    recordarMoraCadaDias: [7, Validators.min(7)],
  });
  protected readonly valores = toSignal(this.credito.valueChanges, { initialValue: this.credito.getRawValue() });

  constructor() {
    effect(() => {
      const c = this.configuracion();
      if (c) this.stockNegativo.setValue(c.permitirStockNegativo);
    });
    effect(() => {
      const p = this.politica();
      if (p) this.credito.patchValue(p);
    });
  }

  protected async guardarReglas(): Promise<void> {
    await this.hacer(async () => {
      await firstValueFrom(this.http.put(api('/api/v1/empresa/configuracion'), { permitirStockNegativo: this.stockNegativo.value }));
      this.avisos.ok('Reglas guardadas.');
    });
  }

  protected async guardarPolitica(): Promise<void> {
    await this.hacer(async () => {
      const politica = await firstValueFrom(this.http.put<PoliticaCredito>(api('/api/v1/cartera/politica'), this.credito.getRawValue()));
      this.ajustes.update(a => ({ ...a, politica }));
      this.avisos.ok('Política de crédito guardada. Aplica a los créditos nuevos.');
    });
  }

  protected async sucursal(s: Sucursal | null): Promise<void> {
    const r = await firstValueFrom(this.dialogo.open<DialogoSucursal, Sucursal | null, Sucursal>(DialogoSucursal, { data: s }).afterClosed());
    if (!r) return;
    this.avisos.ok(s ? 'Sucursal actualizada.' : 'Sucursal creada.');
    this.reemplazar(r);
  }

  /** Cambia solo la lista de sucursales: volver a pedir los ajustes borraría lo que esté sin guardar en las otras pestañas. */
  private reemplazar(s: Sucursal): void {
    this.ajustes.update(a => {
      const lista = a.sucursales ?? [];
      return { ...a, sucursales: lista.some(x => x.id === s.id) ? lista.map(x => (x.id === s.id ? s : x)) : [...lista, s] };
    });
  }

  protected async estadoSucursal(s: Sucursal): Promise<void> {
    await this.hacer(async () => {
      this.reemplazar(await firstValueFrom(this.http.post<Sucursal>(api(`/api/v1/sucursales/${s.id}/${s.activa ? 'inactivar' : 'activar'}`), {})));
      this.avisos.ok(s.activa ? 'Sucursal inactivada.' : 'Sucursal reactivada.');
    });
  }

  private async hacer(accion: () => Promise<void>): Promise<void> {
    this.ocupado.set(true);
    try {
      await accion();
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }
}
