import { HttpErrorResponse } from '@angular/common/http';
import { environment } from '../../environments/environment';
import { Problema } from './modelos';

/** URL completa de un endpoint de la API ("/api/v1/..."). */
export function api(ruta: string): string {
  return `${environment.apiUrl}${ruta}`;
}

/** Mensaje para el usuario a partir de un error de la API (ProblemDetails) o de red. */
export function mensajeError(error: unknown): string {
  error = original(error);
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0 || error.status === 502 || error.status === 503 || error.status === 504)
      return 'No hay conexión con el servidor. Revise su internet e intente de nuevo.';
    const problema = error.error as Problema | null;
    if (problema?.title) return problema.title;
    if (error.status === 403) return 'No tiene permiso para hacer esto.';
    if (error.status === 429) return 'Demasiados intentos. Espere un minuto e intente de nuevo.';
    return 'Ocurrió un error inesperado. Intente de nuevo.';
  }
  return 'Ocurrió un error inesperado. Intente de nuevo.';
}

/** Código del negocio del error (por ejemplo "caja.sin_sesion"), si la API lo envió. */
export function codigoError(error: unknown): string | undefined {
  error = original(error);
  return error instanceof HttpErrorResponse ? (error.error as Problema | null)?.code : undefined;
}

/** Las consultas (consulta.ts) envuelven el error HTTP en otro con `cause`. */
function original(error: unknown): unknown {
  return error instanceof Error && error.cause instanceof HttpErrorResponse ? error.cause : error;
}
