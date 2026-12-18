import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api, mensajeError } from '../../core/api';

/** RF-PLT-08: pide el enlace para restablecer la contraseña. */
@Component({
  selector: 'app-olvide-contrasena',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  template: `
    <div class="pantalla-cuenta">
      <mat-card appearance="outlined">
        <mat-card-content>
          <h1 class="marca">Recuperar la contraseña</h1>
          @if (enviado()) {
            <p class="ok" role="status">
              Si el correo está registrado, le llegará un enlace para crear una contraseña nueva. Vence en 1 hora.
            </p>
            <a mat-button routerLink="/login">Volver a entrar</a>
          } @else {
            <p class="subtitulo">Escriba su correo y le enviaremos un enlace.</p>
            <form [formGroup]="form" (ngSubmit)="enviar()">
              <mat-form-field>
                <mat-label>Correo</mat-label>
                <input matInput type="email" formControlName="email" autocomplete="username" required />
              </mat-form-field>
              @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
              <div class="acciones">
                <a mat-button routerLink="/login">Volver</a>
                <button mat-flat-button type="submit" [disabled]="form.invalid || cargando()">Enviar enlace</button>
              </div>
            </form>
          }
        </mat-card-content>
      </mat-card>
    </div>
  `,
})
export class OlvideContrasena {
  private readonly http = inject(HttpClient);
  protected readonly form = inject(FormBuilder).nonNullable.group({ email: ['', [Validators.required, Validators.email]] });
  protected readonly cargando = signal(false);
  protected readonly enviado = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async enviar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.http.post(api('/api/v1/auth/recuperar'), this.form.getRawValue()));
      this.enviado.set(true);
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.cargando.set(false);
    }
  }
}
