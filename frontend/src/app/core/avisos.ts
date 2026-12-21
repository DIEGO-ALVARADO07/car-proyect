import { Injectable, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { mensajeError } from './api';

/** Mensajes cortos abajo de la pantalla: confirmaciones y errores de la API. */
@Injectable({ providedIn: 'root' })
export class Avisos {
  private readonly snack = inject(MatSnackBar);

  ok(mensaje: string): void {
    this.snack.open(mensaje, 'Cerrar', { duration: 4000 });
  }

  /** Error con un texto propio (no de la API). */
  texto(mensaje: string): void {
    this.snack.open(mensaje, 'Cerrar', { duration: 15000, panelClass: 'aviso-error' });
  }

  error(error: unknown): void {
    this.snack.open(mensajeError(error), 'Cerrar', { duration: 8000, panelClass: 'aviso-error' });
  }
}
