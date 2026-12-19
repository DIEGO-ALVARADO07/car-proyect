import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { api } from '../../core/api';
import { Avisos } from '../../core/avisos';
import { Categoria, Marca } from '../../core/modelos';
import { DatosTexto, DialogoTexto } from '../ventas/dialogos-venta';

/** RF-CAT-01: categorías (con subcategorías) y marcas del catálogo. Las categorías no se borran: se inactivan. */
@Component({
  selector: 'app-catalogo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, MatButtonModule, MatCardModule, MatIconModule, MatTooltipModule],
  template: `
    <div class="encabezado">
      <a mat-icon-button routerLink="/productos" aria-label="Volver a los productos"><mat-icon>arrow_back</mat-icon></a>
      <h1 class="titulo-pagina">Categorías y marcas</h1>
    </div>
    <div class="columnas">
      <mat-card appearance="outlined">
        <mat-card-header>
          <mat-card-title>Categorías</mat-card-title>
        </mat-card-header>
        <mat-card-content>
          <button mat-stroked-button (click)="nuevaCategoria(null)" class="boton"><mat-icon>add</mat-icon> Categoría</button>
          @for (c of arbol(); track c.id) {
            <div class="fila" [class.inactiva]="!c.activa">
              <span class="crece"><strong>{{ c.nombre }}</strong> @if (!c.activa) { <small>· inactiva</small> }</span>
              <button mat-icon-button (click)="nuevaCategoria(c)" matTooltip="Subcategoría" aria-label="Agregar subcategoría"><mat-icon>subdirectory_arrow_right</mat-icon></button>
              <button mat-icon-button (click)="renombrarCategoria(c)" aria-label="Renombrar"><mat-icon>edit</mat-icon></button>
              <button mat-icon-button (click)="estado(c)" [matTooltip]="c.activa ? 'Inactivar' : 'Reactivar'" [attr.aria-label]="c.activa ? 'Inactivar' : 'Reactivar'"><mat-icon>{{ c.activa ? 'visibility_off' : 'visibility' }}</mat-icon></button>
            </div>
            @for (h of c.hijas; track h.id) {
              <div class="fila hija" [class.inactiva]="!h.activa">
                <span class="crece">{{ h.nombre }} @if (!h.activa) { <small>· inactiva</small> }</span>
                <button mat-icon-button (click)="renombrarCategoria(h)" aria-label="Renombrar"><mat-icon>edit</mat-icon></button>
                <button mat-icon-button (click)="estado(h)" [attr.aria-label]="h.activa ? 'Inactivar' : 'Reactivar'"><mat-icon>{{ h.activa ? 'visibility_off' : 'visibility' }}</mat-icon></button>
              </div>
            }
          } @empty { <p class="vacio">Sin categorías.</p> }
        </mat-card-content>
      </mat-card>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>Marcas</mat-card-title></mat-card-header>
        <mat-card-content>
          <button mat-stroked-button (click)="nuevaMarca()" class="boton"><mat-icon>add</mat-icon> Marca</button>
          @for (m of marcas.value() ?? []; track m.id) {
            <div class="fila">
              <span class="crece">{{ m.nombre }}</span>
              <button mat-icon-button (click)="renombrarMarca(m)" aria-label="Renombrar"><mat-icon>edit</mat-icon></button>
            </div>
          } @empty { <p class="vacio">Sin marcas.</p> }
        </mat-card-content>
      </mat-card>
    </div>
  `,
  styles: `
    .encabezado { display: flex; align-items: center; gap: 8px; margin-bottom: 16px; }
    .encabezado h1 { margin: 0; }
    .columnas { display: grid; grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); gap: 16px; align-items: start; }
    mat-card-header { margin-bottom: 8px; }
    .boton { margin-bottom: 8px; }
    .fila { display: flex; align-items: center; gap: 2px; border-bottom: 1px solid var(--mat-sys-outline-variant); min-height: 44px; }
    .fila.hija { padding-left: 28px; }
    .fila.inactiva { opacity: 0.55; }
    .crece { flex: 1; }
    small, .vacio { color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Catalogo {
  private readonly http = inject(HttpClient);
  private readonly dialogo = inject(MatDialog);
  private readonly avisos = inject(Avisos);

  protected readonly categorias = rxResource({ stream: () => this.http.get<Categoria[]>(api('/api/v1/categorias')) });
  protected readonly marcas = rxResource({ stream: () => this.http.get<Marca[]>(api('/api/v1/marcas')) });

  protected readonly arbol = computed(() => {
    const todas = this.categorias.value() ?? [];
    return todas
      .filter(c => !c.categoriaPadreId)
      .map(c => ({ ...c, hijas: todas.filter(h => h.categoriaPadreId === c.id) }));
  });

  private pedir(titulo: string, actual = ''): Promise<string | undefined> {
    return firstValueFrom(
      this.dialogo
        .open<DialogoTexto, DatosTexto & { valor?: string }, string>(DialogoTexto, {
          data: { titulo, mensaje: actual ? `Ahora: ${actual}` : '', etiqueta: 'Nombre', boton: 'Guardar' },
        })
        .afterClosed(),
    );
  }

  private async hacer(accion: () => Promise<unknown>, mensaje: string, recargar: () => void): Promise<void> {
    try {
      await accion();
      this.avisos.ok(mensaje);
      recargar();
    } catch (e) {
      this.avisos.error(e);
    }
  }

  protected async nuevaCategoria(padre: Categoria | null): Promise<void> {
    const nombre = await this.pedir(padre ? `Subcategoría de ${padre.nombre}` : 'Categoría nueva');
    if (!nombre) return;
    await this.hacer(
      () => firstValueFrom(this.http.post(api('/api/v1/categorias'), { nombre, categoriaPadreId: padre?.id ?? null })),
      'Categoría creada.',
      () => this.categorias.reload(),
    );
  }

  protected async renombrarCategoria(c: Categoria): Promise<void> {
    const nombre = await this.pedir('Renombrar categoría', c.nombre);
    if (!nombre) return;
    await this.hacer(
      () => firstValueFrom(this.http.put(api(`/api/v1/categorias/${c.id}`), { nombre, categoriaPadreId: c.categoriaPadreId })),
      'Categoría renombrada.',
      () => this.categorias.reload(),
    );
  }

  protected estado(c: Categoria): Promise<void> {
    return this.hacer(
      () => firstValueFrom(this.http.post(api(`/api/v1/categorias/${c.id}/${c.activa ? 'inactivar' : 'activar'}`), {})),
      c.activa ? 'Categoría inactivada: ya no se ofrece al crear productos.' : 'Categoría reactivada.',
      () => this.categorias.reload(),
    );
  }

  protected async nuevaMarca(): Promise<void> {
    const nombre = await this.pedir('Marca nueva');
    if (!nombre) return;
    await this.hacer(() => firstValueFrom(this.http.post(api('/api/v1/marcas'), { nombre })), 'Marca creada.', () => this.marcas.reload());
  }

  protected async renombrarMarca(m: Marca): Promise<void> {
    const nombre = await this.pedir('Renombrar marca', m.nombre);
    if (!nombre) return;
    await this.hacer(() => firstValueFrom(this.http.put(api(`/api/v1/marcas/${m.id}`), { nombre })), 'Marca renombrada.', () => this.marcas.reload());
  }
}
