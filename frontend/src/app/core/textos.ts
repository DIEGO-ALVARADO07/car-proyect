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

/** RN-11: los canales de cobro que autorizó el cliente (Ley 2300), para leer: "WhatsApp y llamada". */
export function canalesAutorizados(c: { autorizaWhatsapp: boolean; autorizaLlamada: boolean; autorizaEmail: boolean }): string {
  const lista = [c.autorizaWhatsapp && 'WhatsApp', c.autorizaLlamada && 'llamada', c.autorizaEmail && 'correo'].filter(v => v !== false);
  return lista.length ? new Intl.ListFormat('es').format(lista) : 'ninguno';
}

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

export const MOVIMIENTOS_INVENTARIO: Record<string, string> = {
  carga_inicial: 'Carga inicial',
  venta: 'Venta',
  anulacion_venta: 'Anulación de venta',
  devolucion: 'Devolución',
  compra: 'Compra',
  ajuste_conteo: 'Ajuste por conteo',
  ajuste_manual: 'Ajuste manual',
};

export const ESTADOS_CONTEO: Record<string, string> = {
  abierto: 'Contando',
  en_revision: 'En revisión',
  aprobado: 'Aprobado',
  cancelado: 'Cancelado',
};

export const ESTADOS_ORDEN: Record<string, string> = {
  borrador: 'Borrador',
  enviada: 'Enviada',
  parcial: 'Recibida en parte',
  recibida: 'Recibida',
  cancelada: 'Cancelada',
};

export const ESTADOS_RECEPCION: Record<string, string> = {
  en_revision: 'En revisión',
  confirmada: 'Confirmada',
  descartada: 'Descartada',
};

export const FRECUENCIAS_OBLIGACION: Record<string, string> = {
  semanal: 'Cada semana',
  quincenal: 'Cada quince días',
  mensual: 'Cada mes',
  bimestral: 'Cada dos meses',
  trimestral: 'Cada tres meses',
  anual: 'Cada año',
};

export const ESTADOS_OCURRENCIA: Record<string, string> = {
  pendiente: 'Pendiente',
  pagado: 'Pagado',
  vencido: 'Vencido',
  omitido: 'Omitido',
};

export const ESTADOS_IMPORTACION: Record<string, string> = {
  vista_previa: 'Sin confirmar',
  procesando: 'Guardando…',
  procesada: 'Guardada',
  cancelada: 'Descartada',
};

/** Por qué un producto se queda al deshacer su importación. */
export const USOS_PRODUCTO: Record<string, string> = {
  ventas: 'tiene ventas',
  solicitudes: 'está en una solicitud de crédito',
  compras: 'está en una compra',
  conteos: 'está en un conteo físico',
  movimientos: 'tiene otros movimientos de inventario',
  otra_importacion: 'lo cambió otra importación',
};

export const RESULTADOS_FILA: Record<string, string> = {
  ok: 'Lista',
  pendiente: 'Pendiente',
  duplicada: 'Repetida',
  error: 'Con error',
};

const CAMPOS_FALTANTES: Record<string, string> = {
  nombre: 'nombre',
  precio_venta: 'precio',
  costo: 'costo',
  categoria: 'categoría',
  proveedor: 'proveedor',
  marca: 'marca',
};

/** "precio_venta" → "precio"; para decir qué le falta a un producto pendiente. */
export function campoFaltante(campo: string): string {
  return CAMPOS_FALTANTES[campo] ?? campo.replace(/_/g, ' ');
}

export const DESTINATARIOS: Record<string, string> = {
  dueno: 'Dueño',
  vendedores: 'Vendedores',
  responsable: 'Responsable',
  solicitante: 'Quien lo pidió',
  cliente: 'Cliente',
  todos: 'Todos',
};

export const ESTADOS_ENVIO: Record<string, string> = {
  pendiente: 'Pendiente',
  enviado: 'Enviado',
  entregado: 'Entregado',
  leido: 'Leído',
  fallido: 'Falló',
  omitido: 'Omitido',
};

const ENTIDADES: Record<string, string> = {
  productos: 'Producto',
  producto_proveedores: 'Proveedor del producto',
  compatibilidades: 'Vehículo compatible',
  categorias: 'Categoría',
  marcas: 'Marca',
  movimientos_inventario: 'Movimiento de inventario',
  conteos_inventario: 'Conteo físico',
  importaciones_inventario: 'Importación',
  proveedores: 'Proveedor',
  ordenes_compra: 'Orden de compra',
  recepciones: 'Recepción',
  ventas: 'Venta',
  devoluciones: 'Devolución',
  clientes: 'Cliente',
  solicitudes_credito: 'Solicitud de crédito',
  creditos: 'Crédito',
  abonos: 'Abono',
  gestiones_cobro: 'Gestión de cobro',
  cargos_credito: 'Recargo',
  politicas_credito: 'Política de crédito',
  sesiones_caja: 'Caja',
  movimientos_caja: 'Movimiento de caja',
  gastos: 'Gasto',
  categorias_gasto: 'Categoría de gasto',
  obligaciones: 'Pago del negocio',
  usuarios: 'Usuario',
  usuario_roles: 'Rol de usuario',
  sucursales: 'Sucursal',
  tenants: 'Empresa',
  configuracion_empresa: 'Reglas del negocio',
  reglas_notificacion: 'Aviso de la empresa',
};

export const ENTIDADES_AUDITORIA = Object.entries(ENTIDADES).sort((a, b) => a[1].localeCompare(b[1]));

export function entidad(tabla: string): string {
  return ENTIDADES[tabla] ?? tabla.replace(/_/g, ' ');
}

/** "crear" → "Creó", "estado_anulada" → "Pasó a anulada". */
export function accionAuditoria(accion: string): string {
  if (accion === 'crear') return 'Creó';
  if (accion === 'modificar') return 'Modificó';
  if (accion === 'eliminar') return 'Eliminó';
  if (accion === 'reactivar') return 'Reactivó';
  if (accion === 'estado_vista_previa') return 'Deshizo'; // solo una importación vuelve a la vista previa
  if (accion.startsWith('estado_')) return `Pasó a ${accion.slice(7).replace(/_/g, ' ')}`;
  return accion.replace(/_/g, ' ');
}
