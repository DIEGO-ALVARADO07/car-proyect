import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { mensajeError } from '../../core/api';
import { Sesion } from '../../core/sesion';

@Component({
  selector: 'app-login',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule, MatProgressBarModule],
  template: `
    <div class="pantalla-cuenta">
      <mat-card appearance="outlined">
        @if (cargando()) { <mat-progress-bar mode="indeterminate" /> }
        <mat-card-content>
          <h1 class="marca">Inventario</h1>
          <p class="subtitulo">Ingrese con su correo y contraseña.</p>
          <form [formGroup]="form" (ngSubmit)="entrar()">
            <mat-form-field>
              <mat-label>Correo</mat-label>
              <input matInput type="email" formControlName="email" autocomplete="username" required />
            </mat-form-field>
            <mat-form-field>
              <mat-label>Contraseña</mat-label>
              <input matInput type="password" formControlName="password" autocomplete="current-password" required />
            </mat-form-field>
            @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
            <div class="acciones">
              <a mat-button routerLink="/olvide-contrasena">¿Olvidó su contraseña?</a>
              <button mat-flat-button type="submit" [disabled]="form.invalid || cargando()">Entrar</button>
            </div>
          </form>
        </mat-card-content>
      </mat-card>
    </div>
  `,
})
export class Login {
  private readonly sesion = inject(Sesion);
  private readonly router = inject(Router);

  /** A dónde volver después de entrar (lo pone la guarda). */
  readonly volver = input<string>();

  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async entrar(): Promise<void> {
    if (this.form.invalid) return;
    this.cargando.set(true);
    this.error.set(null);
    try {
      const { email, password } = this.form.getRawValue();
      await this.sesion.login(email, password);
      await this.router.navigateByUrl(this.volver() || '/');
    } catch (e) {
      this.error.set(mensajeError(e));
    } finally {
      this.cargando.set(false);
    }
  }
}
