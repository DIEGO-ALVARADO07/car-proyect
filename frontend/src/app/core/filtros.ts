import { Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Observable, debounceTime, map } from 'rxjs';

/** Un campo o un grupo de campos de un formulario. */
interface Campos<T> {
  readonly valueChanges: Observable<unknown>;
  getRawValue(): T;
}

/**
 * Los valores de los filtros de una lista, con una pausa mientras se escribe. Solo cambia si algún valor es
 * distinto: el formulario emite también sin cambios (al abrir, al salir de un campo) y cada emisión pedía la lista otra vez.
 */
export function valoresDe<T>(campos: Campos<T>, pausaMs = 300): Signal<T> {
  const leer = () => {
    const v = campos.getRawValue();
    return (typeof v === 'string' ? v.trim() : v) as T;
  };
  return toSignal(campos.valueChanges.pipe(debounceTime(pausaMs), map(leer)), {
    initialValue: leer(),
    equal: (a, b) => JSON.stringify(a) === JSON.stringify(b),
  });
}

/** El texto de un campo con autocompletar; vacío cuando lo que tiene es la opción elegida y no texto. */
export function textoDe(campo: Campos<unknown>): Signal<string> {
  return toSignal(
    campo.valueChanges.pipe(
      map(v => (typeof v === 'string' ? v.trim() : '')),
      debounceTime(250),
    ),
    { initialValue: '' },
  );
}
