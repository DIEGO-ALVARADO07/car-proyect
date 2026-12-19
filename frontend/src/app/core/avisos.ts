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

  error(error: unknown): void {
    this.snack.open(mensajeError(error), 'Cerrar', { duration: 8000, panelClass: 'aviso-error' });
  }
}
