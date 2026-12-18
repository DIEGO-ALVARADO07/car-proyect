import { MetodoPago, TipoMovimientoCaja } from './modelos';

/** Cómo se leen en pantalla los valores que la API envía en snake_case. */
export const METODOS_PAGO: { valor: MetodoPago; texto: string }[] = [
  { valor: 'efectivo', texto: 'Efectivo' },
  { valor: 'transferencia', texto: 'Transferencia' },
  { valor: 'nequi', texto: 'Nequi' },
  { valor: 'daviplata', texto: 'Daviplata' },
  { valor: 'tarjeta', texto: 'Tarjeta' },
  { valor: 'otro', texto: 'Otro' },
];

export function metodoPago(valor: string | null | undefined): string {
  return METODOS_PAGO.find(m => m.valor === valor)?.texto ?? valor ?? '';
}

const MOVIMIENTOS: Record<TipoMovimientoCaja, string> = {
  venta: 'Venta',
  abono: 'Abono a crédito',
  gasto: 'Gasto',
  ingreso_otro: 'Otro ingreso',
  retiro: 'Retiro',
  anulacion: 'Anulación de venta',
  devolucion: 'Devolución',
};

export function tipoMovimiento(tipo: TipoMovimientoCaja): string {
  return MOVIMIENTOS[tipo] ?? tipo;
}

export const FACTURACION: Record<string, string> = {
  por_facturar: 'Por facturar',
  facturada: 'Facturada',
  no_requiere: 'No requiere',
};
