import { HttpClient } from '@angular/common/http';
import { MatDialog } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { api } from '../../core/api';
import { Importacion } from '../../core/modelos';
import { DatosConfirmar, DialogoConfirmar } from '../../compartido/dialogo-confirmar';

/** RF-IMP-14: pregunta y elimina el archivo de la lista. Devuelve false si el usuario se arrepintió. */
export async function eliminarImportacion(dialogo: MatDialog, http: HttpClient, i: Importacion): Promise<boolean> {
  const productos = i.estado === 'procesada' && i.productosCreados > 0
    ? 'Los productos que importó se quedan en el inventario; si lo que quiere es quitarlos, abra el archivo y use Deshacer antes de eliminarlo. '
    : '';
  const si = await firstValueFrom(
    dialogo
      .open<DialogoConfirmar, DatosConfirmar, boolean>(DialogoConfirmar, {
        data: {
          titulo: `Eliminar ${i.nombreArchivo}`,
          mensaje: `El archivo deja de aparecer en la lista. ${productos}Si se arrepiente, tiene 15 días para pedirle al administrador de la plataforma que lo reactive; después se borra del todo.`,
          boton: 'Eliminar',
          peligro: true,
        },
      })
      .afterClosed(),
  );
  if (!si) return false;
  await firstValueFrom(http.delete(api(`/api/v1/importaciones/${i.id}`)));
  return true;
}
