import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { firstValueFrom } from 'rxjs';
import { api } from '../../core/api';
import { Importacion, PlanDeshacer, ProductosEliminados } from '../../core/modelos';
import { USOS_PRODUCTO } from '../../core/textos';

/** "1 producto", "3.831 productos". */
export function productos(n: number): string {
  return `${n.toLocaleString('es-CO')} ${n === 1 ? 'producto' : 'productos'}`;
}

/** "REF-1 · Bujía: tiene ventas", y al final cuántos no cupieron en la lista. */
export function renglonesEnUso(plan: PlanDeshacer): string[] {
  const renglones = plan.conservados.map(c => `${c.referencia}${c.nombre ? ` · ${c.nombre}` : ''}: ${USOS_PRODUCTO[c.motivo] ?? 'está en uso'}`);
  if (plan.conservar > renglones.length) renglones.push(`y ${(plan.conservar - renglones.length).toLocaleString('es-CO')} más`);
  return renglones;
}

interface DatosEliminar {
  nombre: string;
  /** null = todavía no se había guardado ningún producto de este archivo. */
  plan: PlanDeshacer | null;
}

/**
 * RF-IMP-14: qué se borra con el archivo. Los productos ya usados se avisan aparte y solo se borran si se marca la
 * casilla. Devuelve si hay que incluirlos, o undefined si el usuario se arrepintió.
 */
@Component({
  selector: 'app-dialogo-eliminar-importacion',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatCheckboxModule, MatIconModule],
  template: `
    <h2 mat-dialog-title>Eliminar {{ datos.nombre }}</h2>
    <mat-dialog-content>
      @if (datos.plan; as p) {
        @if (p.retirar > 0) {
          <p>Se {{ p.retirar === 1 ? 'borra' : 'borran' }} del inventario <strong>{{ productos(p.retirar) }}</strong> que cargó este archivo, con sus cantidades.</p>
        }
        @if (p.conservar > 0) {
          <div class="usados" role="alert">
            <p class="titulo"><mat-icon>warning</mat-icon> {{ productos(p.conservar) }} de este archivo ya se {{ p.conservar === 1 ? 'usó' : 'usaron' }}:</p>
            <ul>@for (r of renglones; track $index) { <li>{{ r }}</li> }</ul>
            <mat-checkbox [checked]="incluir()" (change)="incluir.set($event.checked)">
              {{ p.conservar === 1 ? 'Borrarlo también' : 'Borrarlos también' }}
            </mat-checkbox>
            <p class="nota">
              @if (incluir()) {
                {{ p.conservar === 1 ? 'Queda inactivo y en cero: ya no se vende ni cuenta' : 'Quedan inactivos y en cero: ya no se venden ni cuentan' }} en el inventario. Las ventas y compras que ya hizo no cambian.
              } @else {
                Si no la marca, {{ p.conservar === 1 ? 'ese producto se queda' : 'esos productos se quedan' }} en el inventario como {{ p.conservar === 1 ? 'está' : 'están' }}.
              }
            </p>
          </div>
        }
        @if (p.actualizados > 0) {
          <p>{{ p.actualizados === 1 ? 'El producto que ya existía y este archivo actualizó se queda.' : 'Los ' + p.actualizados.toLocaleString('es-CO') + ' productos que ya existían y este archivo actualizó se quedan.' }}</p>
        }
      } @else {
        <p>Este archivo no tiene productos en el inventario: solo se borra de la lista.</p>
      }
      <p class="nota">Si se arrepiente, tiene 15 días para pedirle al administrador de la plataforma que lo recupere; después se borra del todo.</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancelar</button>
      <button mat-flat-button class="peligro" [mat-dialog-close]="incluir()">Eliminar</button>
    </mat-dialog-actions>
  `,
  styles: `
    .peligro { background: var(--mat-sys-error); color: var(--mat-sys-on-error); }
    .usados { padding: 8px 12px; border-radius: 8px; background: var(--mat-sys-error-container); color: var(--mat-sys-on-error-container); margin-bottom: 12px; }
    .usados mat-checkbox { --mat-checkbox-label-text-color: var(--mat-sys-on-error-container); }
    .titulo { display: flex; align-items: center; gap: 8px; font-weight: 500; margin: 0 0 4px; }
    ul { margin: 0; padding-left: 20px; max-height: 180px; overflow-y: auto; }
    .nota { font: var(--mat-sys-body-small); }
    .usados .nota { margin: 0; }
  `,
})
export class DialogoEliminarImportacion {
  protected readonly datos = inject<DatosEliminar>(MAT_DIALOG_DATA);
  protected readonly incluir = signal(false);
  protected readonly productos = productos;
  protected readonly renglones = this.datos.plan ? renglonesEnUso(this.datos.plan) : [];
}

/** Pregunta y elimina el archivo con sus productos. Devuelve el mensaje de lo que pasó, o null si el usuario se arrepintió. */
export async function eliminarImportacion(dialogo: MatDialog, http: HttpClient, i: Importacion): Promise<string | null> {
  const ruta = api(`/api/v1/importaciones/${i.id}`);
  const plan = i.estado === 'procesada' ? await firstValueFrom(http.get<PlanDeshacer>(`${ruta}/deshacer`)) : null;
  const incluirUsados = await firstValueFrom(
    dialogo.open<DialogoEliminarImportacion, DatosEliminar, boolean>(DialogoEliminarImportacion, { data: { nombre: i.nombreArchivo, plan } }).afterClosed(),
  );
  if (typeof incluirUsados !== 'boolean') return null;
  const r = await firstValueFrom(http.delete<ProductosEliminados>(ruta, { params: new HttpParams().set('incluirUsados', incluirUsados) }));
  const borrados = r.borrados + r.inactivados;
  return `Archivo eliminado${borrados ? ` con ${productos(borrados)}` : ''}.` + (r.conservados ? ` Se quedan ${r.conservados.toLocaleString('es-CO')} que ya se usaron.` : '');
}
