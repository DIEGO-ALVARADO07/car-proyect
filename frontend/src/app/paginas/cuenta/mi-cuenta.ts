import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { PreferenciasNotificacion } from '../../core/modelos';
import { ErrorPush, EstadoPush, PushNavegador } from '../../core/push';
import { Sesion } from '../../core/sesion';

const SEGURA = /^(?=.*[A-Za-z])(?=.*\d).{8,}$/;

const TEXTO_PUSH: Record<EstadoPush, string> = {
  revisando: 'Revisando…',
  no_soportado: 'Este navegador no permite avisos push (en iPhone o iPad, instale primero la aplicación en la pantalla de inicio).',
  sin_configurar: 'El servidor todavía no tiene configurados los avisos push; pídaselo al administrador de la plataforma.',
  bloqueado: 'Los avisos están bloqueados para este sitio. Permítalos en el candado junto a la dirección y vuelva a cargar la página.',
  inactivo: 'Al encenderlo, el navegador le pedirá permiso. Los avisos llegan aunque la pestaña esté cerrada, según lo que marque abajo en Push.',
  activo: 'Los avisos le llegan a este navegador según lo que marque abajo en Push. Al cerrar sesión dejan de llegar.',
};

/** Mis datos, cambiar mi contraseña y cómo quiero recibir las notificaciones (RF-NOT-05). */
@Component({
  selector: 'app-mi-cuenta',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    ReactiveFormsModule, MatButtonModule, MatCardModule, MatCheckboxModule, MatFormFieldModule, MatIconModule, MatInputModule,
    MatSlideToggleModule,
  ],
  template: `
    <h1 class="titulo-pagina">Mi cuenta</h1>
    <div class="columnas">
      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ sesion.usuario()?.nombre }}</mat-card-title><mat-card-subtitle>{{ sesion.usuario()?.email }}</mat-card-subtitle></mat-card-header>
        <mat-card-content>
          <h3>Cambiar la contraseña</h3>
          <form [formGroup]="clave" (ngSubmit)="cambiarClave()" class="formulario">
            <mat-form-field>
              <mat-label>Contraseña actual</mat-label>
              <input matInput type="password" formControlName="actual" autocomplete="current-password" required />
            </mat-form-field>
            <mat-form-field>
              <mat-label>Contraseña nueva</mat-label>
              <input matInput type="password" formControlName="nueva" autocomplete="new-password" required />
              <mat-hint>Al menos 8 caracteres, con letras y números</mat-hint>
            </mat-form-field>
            <mat-form-field>
              <mat-label>Repetir la nueva</mat-label>
              <input matInput type="password" formControlName="repetir" autocomplete="new-password" required />
            </mat-form-field>
            @if (errorClave()) { <p class="negativo">{{ errorClave() }}</p> }
            <p class="nota">Al cambiarla se cierran sus sesiones y vuelve a entrar con la nueva.</p>
            <button mat-flat-button type="submit" [disabled]="clave.invalid || ocupado()">Cambiar la contraseña</button>
          </form>
        </mat-card-content>
      </mat-card>

      @if (sesion.usuario()?.tenantId) {
      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>Notificaciones</mat-card-title><mat-card-subtitle>La campanita siempre las muestra; aquí elige si además le llegan al celular o a este navegador.</mat-card-subtitle></mat-card-header>
        <mat-card-content>
          <div class="push">
            <mat-slide-toggle [checked]="push.estado() === 'activo'" [disabled]="!puedeCambiarPush() || cambiandoPush()" (change)="cambiarPush($event.checked)">
              Avisos en este navegador
            </mat-slide-toggle>
            <p class="nota">{{ textoPush() }}</p>
          </div>
          @if (preferencias.value(); as p) {
            <table class="tabla">
              <thead><tr><th>Aviso</th><th class="centro">Push</th><th class="centro">WhatsApp</th></tr></thead>
              <tbody>
                @for (e of eventos(); track e.evento; let i = $index) {
                  <tr>
                    <td>{{ e.nombre }}</td>
                    <td class="centro"><mat-checkbox [checked]="e.recibirPush" (change)="marcar(i, 'recibirPush', $event.checked)" [aria-label]="'Push: ' + e.nombre" /></td>
                    <td class="centro">
                      @if (e.admiteWhatsapp) { <mat-checkbox [checked]="e.recibirWhatsapp" (change)="marcar(i, 'recibirWhatsapp', $event.checked)" [aria-label]="'WhatsApp: ' + e.nombre" /> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            <mat-slide-toggle [formControl]="conSilencio" class="silencio">No molestar en un horario</mat-slide-toggle>
            @if (conSilencio.value) {
              <div class="fila">
                <mat-form-field><mat-label>Desde</mat-label><input matInput type="time" [formControl]="desde" /></mat-form-field>
                <mat-form-field><mat-label>Hasta</mat-label><input matInput type="time" [formControl]="hasta" /></mat-form-field>
              </div>
            }
            <button mat-stroked-button (click)="guardarPreferencias()" [disabled]="ocupado()">Guardar preferencias</button>
          } @else if (preferencias.error()) {
            <p class="negativo">{{ error(preferencias.error()) }}</p>
          }
        </mat-card-content>
      </mat-card>
      }
    </div>
  `,
  styles: `
    .columnas { display: grid; grid-template-columns: repeat(auto-fit, minmax(340px, 1fr)); gap: 16px; align-items: start; }
    mat-card-header { margin-bottom: 12px; }
    h3 { font: var(--mat-sys-title-small); margin: 0 0 12px; }
    .formulario { display: flex; flex-direction: column; gap: 8px; }
    .nota { color: var(--mat-sys-on-surface-variant); font: var(--mat-sys-body-small); }
    .tabla { width: 100%; border-collapse: collapse; margin-bottom: 16px; }
    .tabla th, .tabla td { padding: 2px 6px; border-bottom: 1px solid var(--mat-sys-outline-variant); text-align: left; }
    .centro { text-align: center !important; }
    .silencio { display: block; margin-bottom: 12px; }
    .fila { display: flex; gap: 12px; }
    .push { margin-bottom: 16px; padding-bottom: 8px; border-bottom: 1px solid var(--mat-sys-outline-variant); }
  `,
})
export class MiCuenta {
  private readonly http = inject(HttpClient);
  private readonly avisos = inject(Avisos);
  private readonly router = inject(Router);
  protected readonly sesion = inject(Sesion);
  protected readonly push = inject(PushNavegador);
  protected readonly cambiandoPush = signal(false);
  protected readonly puedeCambiarPush = computed(() => ['inactivo', 'activo'].includes(this.push.estado()));
  protected readonly textoPush = computed(() => TEXTO_PUSH[this.push.estado()]);
  protected readonly error = mensajeError;
  protected readonly ocupado = signal(false);
  protected readonly errorClave = signal<string | null>(null);
  protected readonly clave = inject(FormBuilder).nonNullable.group({
    actual: ['', Validators.required],
    nueva: ['', [Validators.required, Validators.pattern(SEGURA)]],
    repetir: ['', Validators.required],
  });

  /** El Super Admin no es de una empresa: no tiene notificaciones. */
  protected readonly preferencias = rxResource({
    params: () => (this.sesion.usuario()?.tenantId ? true : undefined),
    stream: () => this.http.get<PreferenciasNotificacion>(api('/api/v1/notificaciones/preferencias')),
  });
  protected readonly eventos = signal<PreferenciasNotificacion['eventos']>([]);
  protected readonly conSilencio = new FormControl(false, { nonNullable: true });
  protected readonly desde = new FormControl('21:00', { nonNullable: true });
  protected readonly hasta = new FormControl('07:00', { nonNullable: true });

  constructor() {
    if (this.sesion.usuario()?.tenantId) void this.push.revisar().catch(() => this.push.estado.set('sin_configurar'));
    effect(() => {
      const p = this.preferencias.value();
      if (!p) return;
      this.eventos.set(p.eventos);
      this.conSilencio.setValue(!!p.silencio);
      if (p.silencio) {
        this.desde.setValue(p.silencio.desde.slice(0, 5));
        this.hasta.setValue(p.silencio.hasta.slice(0, 5));
      }
    });
  }

  /** RF-NOT-02: el navegador pide el permiso solo cuando el usuario lo enciende aquí. */
  protected async cambiarPush(activar: boolean): Promise<void> {
    this.cambiandoPush.set(true);
    try {
      if (activar) {
        await this.push.activar();
        if (this.push.estado() === 'activo') this.avisos.ok('Listo: los avisos le llegarán a este navegador.');
      } else {
        await this.push.desactivar();
      }
    } catch (e) {
      await this.push.revisar().catch(() => undefined);
      if (e instanceof ErrorPush && e.message) this.avisos.texto(e.message);
      else this.avisos.error(e instanceof ErrorPush ? e.original : e);
    } finally {
      this.cambiandoPush.set(false);
    }
  }

  protected marcar(i: number, campo: 'recibirPush' | 'recibirWhatsapp', valor: boolean): void {
    this.eventos.update(es => es.map((e, j) => (j === i ? { ...e, [campo]: valor } : e)));
  }

  protected async guardarPreferencias(): Promise<void> {
    this.ocupado.set(true);
    try {
      await firstValueFrom(
        this.http.put(api('/api/v1/notificaciones/preferencias'), {
          eventos: this.eventos().map(e => ({ evento: e.evento, recibirPush: e.recibirPush, recibirWhatsapp: e.recibirWhatsapp })),
          silencio: this.conSilencio.value ? { desde: `${this.desde.value}:00`, hasta: `${this.hasta.value}:00` } : null,
        }),
      );
      this.avisos.ok('Preferencias guardadas.');
    } catch (e) {
      this.avisos.error(e);
    } finally {
      this.ocupado.set(false);
    }
  }

  protected async cambiarClave(): Promise<void> {
    const v = this.clave.getRawValue();
    if (v.nueva !== v.repetir) {
      this.errorClave.set('Las contraseñas nuevas no coinciden.');
      return;
    }
    this.errorClave.set(null);
    this.ocupado.set(true);
    try {
      await firstValueFrom(this.http.post(api('/api/v1/auth/cambiar-password'), { passwordActual: v.actual, passwordNueva: v.nueva }));
      this.sesion.cerrarLocal();
      this.avisos.ok('Contraseña cambiada. Entre con la nueva.');
      await this.router.navigateByUrl('/login');
    } catch (e) {
      this.errorClave.set(mensajeError(e));
    } finally {
      this.ocupado.set(false);
    }
  }
}
