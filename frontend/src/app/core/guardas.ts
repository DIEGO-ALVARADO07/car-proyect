import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Sesion } from './sesion';

/** Pantallas que piden sesión iniciada. */
export const conSesion: CanActivateFn = (_ruta, estado) => {
  const sesion = inject(Sesion);
  return sesion.autenticado() || inject(Router).createUrlTree(['/login'], { queryParams: { volver: estado.url } });
};

/** Login, activar cuenta, recuperar contraseña: con sesión iniciada se va al inicio. */
export const sinSesion: CanActivateFn = () => !inject(Sesion).autenticado() || inject(Router).createUrlTree(['/']);

/** Pantallas que piden un permiso (además, la API lo vuelve a validar). */
export function conPermiso(permiso: string): CanActivateFn {
  return () => inject(Sesion).tiene(permiso) || inject(Router).createUrlTree(['/']);
}

/** Pantallas que sirven con cualquiera de varios permisos (por ejemplo, Ajustes del negocio). */
export function conAlgunPermiso(...permisos: string[]): CanActivateFn {
  return () => {
    const sesion = inject(Sesion);
    return permisos.some(p => sesion.tiene(p)) || inject(Router).createUrlTree(['/']);
  };
}

/** Pantallas de la plataforma: solo el Super Admin. */
export const conSuperAdmin: CanActivateFn = () => inject(Sesion).esSuperAdmin() || inject(Router).createUrlTree(['/']);
