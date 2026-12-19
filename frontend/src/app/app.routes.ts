import { Routes } from '@angular/router';
import { conPermiso, conSesion, sinSesion } from './core/guardas';

export const routes: Routes = [
  // Sin sesión: entrar y crear o recuperar la contraseña con el enlace del correo.
  { path: 'login', canActivate: [sinSesion], loadComponent: () => import('./paginas/cuenta/login').then(m => m.Login), title: 'Entrar' },
  {
    path: 'olvide-contrasena',
    canActivate: [sinSesion],
    loadComponent: () => import('./paginas/cuenta/olvide-contrasena').then(m => m.OlvideContrasena),
    title: 'Recuperar la contraseña',
  },
  {
    path: 'activar-cuenta',
    loadComponent: () => import('./paginas/cuenta/nueva-contrasena').then(m => m.NuevaContrasena),
    data: { invitacion: true },
    title: 'Crear la contraseña',
  },
  {
    path: 'restablecer-contrasena',
    loadComponent: () => import('./paginas/cuenta/nueva-contrasena').then(m => m.NuevaContrasena),
    data: { invitacion: false },
    title: 'Contraseña nueva',
  },

  // Con sesión: dentro del marco con el menú.
  {
    path: '',
    canActivate: [conSesion],
    loadComponent: () => import('./layout/estructura').then(m => m.Estructura),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'inicio' },
      { path: 'inicio', loadComponent: () => import('./paginas/inicio/inicio').then(m => m.Inicio), title: 'Inicio' },
      {
        path: 'productos',
        canActivate: [conPermiso('productos.ver')],
        loadComponent: () => import('./paginas/productos/productos').then(m => m.Productos),
        title: 'Productos',
      },
      {
        path: 'caja',
        canActivate: [conPermiso('caja.operar')],
        loadComponent: () => import('./paginas/caja/caja').then(m => m.Caja),
        title: 'Mi caja',
      },
      {
        path: 'ventas',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/ventas/ventas').then(m => m.Ventas),
        title: 'Ventas',
      },
      {
        path: 'ventas/nueva',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/ventas/nueva-venta').then(m => m.NuevaVenta),
        title: 'Nueva venta',
      },
      {
        path: 'ventas/:id',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/ventas/detalle-venta').then(m => m.DetalleVenta),
        title: 'Venta',
      },
      {
        path: 'clientes',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/clientes/clientes').then(m => m.Clientes),
        title: 'Clientes',
      },
      {
        path: 'clientes/:id',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/clientes/detalle-cliente').then(m => m.DetalleCliente),
        title: 'Cliente',
      },
      {
        path: 'cartera',
        canActivate: [conPermiso('cartera.ver')],
        loadComponent: () => import('./paginas/cartera/cartera').then(m => m.Cartera),
        title: 'Cartera',
      },
      {
        path: 'cartera/agenda',
        canActivate: [conPermiso('cartera.ver')],
        loadComponent: () => import('./paginas/cartera/agenda').then(m => m.Agenda),
        title: 'Agenda de cobro',
      },
      {
        path: 'cartera/:id',
        canActivate: [conPermiso('cartera.ver')],
        loadComponent: () => import('./paginas/cartera/detalle-credito').then(m => m.DetalleCredito),
        title: 'Crédito',
      },
      {
        path: 'solicitudes-credito',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/cartera/solicitudes').then(m => m.Solicitudes),
        title: 'Solicitudes de crédito',
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
