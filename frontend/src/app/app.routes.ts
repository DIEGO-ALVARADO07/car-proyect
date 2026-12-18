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
    ],
  },
  { path: '**', redirectTo: '' },
];
