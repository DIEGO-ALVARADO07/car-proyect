import { Signal, computed, untracked } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';

/** Los datos de una pantalla: lo que devolvió la API, si está cargando y el error, si lo hubo. */
export interface Consulta<T> {
  /** Lo que devolvió la API; `undefined` mientras carga por primera vez o si falló. */
  readonly value: Signal<T | undefined>;
  readonly error: Signal<Error | undefined>;
  readonly isLoading: Signal<boolean>;
  reload(): void;
  /** Reemplaza lo cargado, por ejemplo con lo que devolvió la API al guardar. */
  set(valor: T): void;
  /** Cambia una parte de lo cargado. No hace nada si todavía no hay datos. */
  update(cambio: (valor: T) => T): void;
}

/**
 * `rxResource` con una diferencia: si la petición falla, `value()` queda en `undefined`. El de Angular lanza un
 * error al leerlo, y como las plantillas leen `value()` la pantalla quedaba en blanco sin mostrar el mensaje.
 * Con `params` en `undefined` no pide nada; al cambiar los `params` vuelve a pedir.
 */
export function consulta<T, P = undefined>(opciones: {
  params?: () => P;
  stream: (contexto: { params: Exclude<P, undefined> }) => Observable<T>;
}): Consulta<T> {
  const { params, stream } = opciones;
  const recurso = params ? rxResource<T, P>({ params, stream }) : rxResource<T, null>({ params: () => null, stream: () => stream({ params: undefined as never }) });
  const value = computed(() => (recurso.hasValue() ? recurso.value() : undefined));
  return {
    value,
    error: recurso.error,
    isLoading: recurso.isLoading,
    reload: () => void recurso.reload(),
    set: valor => recurso.set(valor),
    update: cambio => {
      const actual = untracked(value);
      if (actual !== undefined) recurso.set(cambio(actual));
    },
  };
}
