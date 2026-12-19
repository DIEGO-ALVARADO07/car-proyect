import { Injectable } from '@angular/core';
import { NativeDateAdapter } from '@angular/material/core';

/**
 * Las fechas escritas a mano se leen como en Colombia: día/mes/año ("18/12/2026", "18-12-26").
 * El adaptador nativo usa Date.parse, que solo entiende el formato de Estados Unidos.
 */
@Injectable()
export class AdaptadorFechas extends NativeDateAdapter {
  override parse(valor: unknown, formato?: unknown): Date | null {
    if (typeof valor === 'string') {
      const partes = /^\s*(\d{1,2})[/.-](\d{1,2})[/.-](\d{2}|\d{4})\s*$/.exec(valor);
      if (partes) {
        const dia = Number(partes[1]);
        const mes = Number(partes[2]) - 1;
        const anio = partes[3].length === 2 ? 2000 + Number(partes[3]) : Number(partes[3]);
        const fecha = new Date(anio, mes, dia);
        // 31/02 no existe: se marca inválida en vez de pasar al 3 de marzo.
        return fecha.getDate() === dia && fecha.getMonth() === mes ? fecha : this.invalid();
      }
    }
    return super.parse(valor, formato);
  }
}
