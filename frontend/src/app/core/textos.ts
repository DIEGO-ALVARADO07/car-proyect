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

export const ESTADOS_CREDITO: Record<string, string> = {
  al_dia: 'Al día',
  vencido: 'En mora',
  pagado: 'Pagado',
  anulado: 'Anulado',
  incobrable: 'Incobrable',
};

export const ESTADOS_CUOTA: Record<string, string> = {
  pendiente: 'Pendiente',
  parcial: 'Abono parcial',
  pagada: 'Pagada',
  vencida: 'Vencida',
};

export const CANALES_GESTION: { valor: string; texto: string }[] = [
  { valor: 'llamada', texto: 'Llamada' },
  { valor: 'whatsapp', texto: 'WhatsApp' },
  { valor: 'presencial_tienda', texto: 'En la tienda' },
  { valor: 'email', texto: 'Correo' },
  { valor: 'otro', texto: 'Otro' },
];

export const RESULTADOS_GESTION: { valor: string; texto: string }[] = [
  { valor: 'contactado', texto: 'Contactado' },
  { valor: 'no_contesta', texto: 'No contesta' },
  { valor: 'promesa_pago', texto: 'Promete pagar' },
  { valor: 'pago_realizado', texto: 'Dice que ya pagó' },
  { valor: 'rechaza', texto: 'Se niega a pagar' },
  { valor: 'numero_errado', texto: 'Número errado' },
];

export function texto(lista: { valor: string; texto: string }[], valor: string | null | undefined): string {
  return lista.find(x => x.valor === valor)?.texto ?? valor ?? '';
}

export const FRECUENCIAS: Record<string, string> = {
  unica: 'Un solo pago',
  semanal: 'Semanal',
  quincenal: 'Quincenal',
  mensual: 'Mensual',
};

export const ESTADOS_SOLICITUD: Record<string, string> = {
  pendiente: 'Pendiente',
  aprobada: 'Aprobada',
  rechazada: 'Rechazada',
  vencida: 'Vencida',
  cancelada: 'Retirada',
};
