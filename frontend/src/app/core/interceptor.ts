import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { Sesion } from './sesion';

/** Endpoints de la sesión: no llevan token ni se reintentan. */
const SIN_SESION = ['/auth/login', '/auth/refresh', '/auth/logout', '/auth/activar', '/auth/recuperar', '/auth/restablecer'];

function conToken(req: HttpRequest<unknown>, token: string | null): HttpRequest<unknown> {
  return token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;
}

/**
 * Agrega el token de acceso a las peticiones de la API. Si la API responde 401 (token vencido),
 * renueva la sesión una vez y repite la petición; si no se puede, vuelve al login.
 */
export const interceptorSesion: HttpInterceptorFn = (req, next) => {
  if (!req.url.includes('/api/') || SIN_SESION.some(r => req.url.includes(r))) return next(req);

  const sesion = inject(Sesion);
  const router = inject(Router);
  return next(conToken(req, sesion.token)).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401) return throwError(() => error);
      return from(sesion.renovar()).pipe(
        switchMap(renovada => {
          if (!renovada) {
            // Si el servidor rechazó la sesión, al login; si solo falló la conexión, se muestra el error y ya.
            if (!sesion.autenticado()) void router.navigateByUrl('/login');
            return throwError(() => error);
          }
          return next(conToken(req, sesion.token));
        }),
      );
    }),
  );
};
