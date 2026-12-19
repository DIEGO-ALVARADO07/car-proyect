import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatTabsModule } from '@angular/material/tabs';
import { RouterLink, RouterLinkActive } from '@angular/router';

/** Pestañas de Compras: faltantes, órdenes y recepciones. */
@Component({
  selector: 'app-pestanas-compras',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatTabsModule, RouterLink, RouterLinkActive],
  template: `
    <nav mat-tab-nav-bar [tabPanel]="panel" class="pestanas">
      @for (p of pestanas; track p.ruta) {
        <a mat-tab-link [routerLink]="p.ruta" routerLinkActive #activa="routerLinkActive" [active]="activa.isActive">{{ p.texto }}</a>
      }
    </nav>
    <mat-tab-nav-panel #panel />
  `,
  styles: `.pestanas { margin-bottom: 16px; }`,
})
export class PestanasCompras {
  protected readonly pestanas = [
    { ruta: '/compras/faltantes', texto: 'Faltantes' },
    { ruta: '/compras/ordenes', texto: 'Órdenes de compra' },
    { ruta: '/compras/recepciones', texto: 'Recepciones' },
  ];
}
