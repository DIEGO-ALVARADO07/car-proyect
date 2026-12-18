import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';
import { Sesion } from '../../core/sesion';

/** RNF-SEG-03: al menos 8 caracteres, con letras y números (la API vuelve a validarlo). */
function contrasenaSegura(control: AbstractControl): ValidationErrors | null {
  const v = String(control.value ?? '');
  return v.length >= 8 && /\p{L}/u.test(v) && /\d/.test(v) ? null : { debil: true };
}

/**
 * Crear la contraseña con el enlace del correo: la primera vez (invitación, RF-PLT-17) o al
 * recuperarla (RF-PLT-08). La ruta dice cuál es.
 */
@Component({
  selector: 'app-nueva-contrasena',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <div class="pantalla-cuenta">
      <mat-card appearance="outlined">
        <mat-card-content>
          <h1 class="marca">{{ esInvitacion() ? 'Bienvenido' : 'Contraseña nueva' }}</h1>
          @if (!token()) {
            <p class="error">El enlace no es válido. Pida uno nuevo.</p>
            <a mat-button routerLink="/login">Ir a entrar</a>
          } @else if (listo()) {
            <p class="ok" role="status">Listo: ya puede entrar con su contraseña nueva.</p>
            <a mat-flat-button routerLink="/login">Entrar</a>
          } @else {
            <p class="subtitulo">
              {{ esInvitacion() ? 'Cree su contraseña para empezar.' : 'Escriba su contraseña nueva.' }}
              Mínimo 8 caracteres, con letras y números.
            </p>
            <form [formGroup]="form" (ngSubmit)="guardar()">
              <mat-form-field>
                <mat-label>Contraseña</mat-label>
                <input matInput type="password" formControlName="password" autocomplete="new-password" required />
                @if (form.controls.password.hasError('debil') && form.controls.password.touched) {
                  <mat-error>Mínimo 8 caracteres, con letras y números.</mat-error>
                }
              </mat-form-field>
              <mat-form-field>
                <mat-label>Repita la contraseña</mat-label>
                <input matInput type="password" formControlName="confirmacion" autocomplete="new-password" required />
              </mat-form-field>
              @if (noCoinciden()) { <div class="error">Las contraseñas no coinciden.</div> }
              @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
              <div class="acciones">
                <span></span>
                <button mat-flat-button type="submit" [disabled]="form.invalid || cargando()">Guardar</button>
              </div>
            </form>
          }
        </mat-card-content>
      </mat-card>
    </div>
  `,
})
export class NuevaContrasena {
  private readonly http = inject(HttpClient);
  private readonly sesion = inject(Sesion);
  private readonly router = inject(Router);

  /** Viene en el enlace del correo (?token=...). */
  readonly token = input<string>();
  protected readonly esInvitacion = signal(inject(ActivatedRoute).snapshot.data['invitacion'] === true);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', [Validators.required, contrasenaSegura]],
    confirmacion: ['', Validators.required],
  });
  protected readonly cargando = signal(false);
  protected readonly listo = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly noCoinciden = signal(false);

  protected async guardar(): Promise<void> {
    const { password, confirmacion } = this.form.getRawValue();
    this.noCoinciden.set(password !== confirmacion);
    if (this.form.invalid || this.noCoinciden()) return;
    this.cargando.set(true);
    this.error.set(null);
    try {
      if (this.esInvitacion()) {
        await this.sesion.activar(this.token()!, password);
        await this.router.navigateByUrl('/');
      } else {
        await firstValueFrom(this.http.post(api('/api/v1/auth/restablecer'), { token: this.token(), password }));
        this.listo.set(true);
      }
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.cargando.set(false);
    }
  }
}
