import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';

export interface DatosConfirmar {
  titulo: string;
  mensaje: string;
  boton: string;
  peligro?: boolean;
}

/** Pregunta de sí o no antes de una acción que no se puede deshacer. Devuelve true si se confirma. */
@Component({
  selector: 'app-dialogo-confirmar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ datos.titulo }}</h2>
    <mat-dialog-content><p>{{ datos.mensaje }}</p></mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button [mat-dialog-close]="false">Cancelar</button>
      <button mat-flat-button [class.peligro]="datos.peligro" [mat-dialog-close]="true">{{ datos.boton }}</button>
    </mat-dialog-actions>
  `,
  styles: `.peligro { background: var(--mat-sys-error); color: var(--mat-sys-on-error); }`,
})
export class DialogoConfirmar {
  protected readonly datos = inject<DatosConfirmar>(MAT_DIALOG_DATA);
}
