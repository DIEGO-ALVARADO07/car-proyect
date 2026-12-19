/** Tipos de las respuestas de la API (solo lo que usa la web). Los enums llegan en snake_case. */

export interface Tokens {
  accessToken: string;
  accessTokenExpiraEn: string;
  refreshToken: string;
  refreshTokenExpiraEn: string;
}

export interface UsuarioActual {
  id: string;
  nombre: string;
  email: string;
  tenantId: string | null;
  roles: string[];
  permisos: string[];
}

export interface Pagina<T> {
  items: T[];
  numero: number;
  tamano: number;
  total: number;
  totalPaginas: number;
}

/** Error de la API (ProblemDetails con el código del negocio). */
export interface Problema {
  title?: string;
  status?: number;
  code?: string;
  detail?: string;
}

export interface Producto {
  id: string;
  referencia: string;
  nombre: string | null;
  categoriaNombre: string | null;
  marcaNombre: string | null;
  unidadMedida: string;
  precioVenta: number | null;
  costo: number | null;
  margenPct: number | null;
  stockMinimo: number;
  ubicacion: string | null;
  estado: 'activo' | 'pendiente' | 'inactivo';
  stock: number;
  camposFaltantes: string[];
}

export type Periodo = 'dia' | 'semana' | 'mes';

export interface ResumenFinanciero {
  desde: string;
  hasta: string;
  numeroVentas: number;
  ventasContado: number;
  ventasCredito: number;
  totalVentas: number;
  costoVentas: number;
  margenBruto: number;
  margenPct: number;
  gastos: number;
  utilidad: number;
  abonosRecibidos: number;
  entradas: number;
  salidas: number;
  flujoEfectivoNeto: number;
  ventasAnuladas: number;
}

export interface Variacion {
  totalVentas: number | null;
  margenBruto: number | null;
  gastos: number | null;
  utilidad: number | null;
  flujoEfectivoNeto: number | null;
  numeroVentas: number | null;
}

export interface ProductoTop {
  productoId: string;
  referencia: string;
  descripcion: string;
  cantidad: number;
  totalVentas: number;
  margenBruto: number;
}

export interface PanelFinanzas {
  periodo: Periodo;
  actual: ResumenFinanciero;
  anterior: ResumenFinanciero;
  variacion: Variacion;
  topPorVentas: ProductoTop[];
  porMetodoPago: { metodoPago: string; cobrado: number; devuelto: number; pagado: number; neto: number }[];
}

// ---------- Caja y ventas ----------

export type MetodoPago = 'efectivo' | 'transferencia' | 'nequi' | 'daviplata' | 'tarjeta' | 'otro';

export type TipoMovimientoCaja = 'venta' | 'abono' | 'gasto' | 'ingreso_otro' | 'retiro' | 'anulacion' | 'devolucion';

export interface MovimientoCaja {
  id: string;
  tipo: TipoMovimientoCaja;
  metodoPago: MetodoPago;
  valor: number;
  documentoTipo: string | null;
  descripcion: string | null;
  fecha: string;
}

export interface SesionCaja {
  id: string;
  cajaNombre: string;
  usuarioNombre: string;
  estado: 'abierta' | 'cerrada';
  abiertaEn: string;
  montoApertura: number;
  efectivoEsperado: number;
  cerradaEn: string | null;
  efectivoContado: number | null;
  diferencia: number | null;
  justificacion: string | null;
  porMetodo: { metodoPago: MetodoPago; entradas: number; salidas: number; neto: number }[];
  movimientos: MovimientoCaja[];
}

export interface ClienteResumen {
  id: string;
  tipoDocumento: string;
  numeroDocumento: string;
  nombre: string;
  telefono: string | null;
}

export interface VentaLinea {
  id: string;
  productoId: string;
  referencia: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  descuento: number;
  subtotal: number;
  costoUnitario: number | null;
}

export interface Venta {
  id: string;
  numero: string;
  fecha: string;
  tipo: 'contado' | 'credito';
  estado: 'registrada' | 'anulada';
  sucursalNombre: string;
  vendedorNombre: string;
  cliente: ClienteResumen | null;
  subtotal: number;
  descuentoTotal: number;
  total: number;
  costoTotal: number | null;
  margen: number | null;
  requiereFacturaElectronica: boolean;
  estadoFacturacion: 'por_facturar' | 'facturada' | 'no_requiere';
  numeroFacturaExterna: string | null;
  motivoAnulacion: string | null;
  notas: string | null;
  lineas: VentaLinea[];
  pagos: { metodoPago: MetodoPago; valor: number; referencia: string | null }[];
  creditoId: string | null;
}

export interface VentaResumen {
  id: string;
  numero: string;
  fecha: string;
  tipo: 'contado' | 'credito';
  estado: 'registrada' | 'anulada';
  vendedorNombre: string;
  clienteNombre: string | null;
  total: number;
  requiereFacturaElectronica: boolean;
  estadoFacturacion: string;
  numeroFacturaExterna: string | null;
}

/** Venta a crédito que espera la aprobación del Dueño (primer crédito del cliente). */
export interface SolicitudCredito {
  id: string;
  cliente: ClienteResumen;
  total: number;
  estado: string;
}

export interface CuotaPlan {
  numero: number;
  fechaVencimiento: string;
  capital: number;
  interes: number;
  valor: number;
}

export interface PlanCredito {
  capital: number;
  interesTotal: number;
  total: number;
  tasaInteresMensualPct: number;
  tasaEfectivaAnualPct: number;
  cuotas: CuotaPlan[];
}

export interface Devolucion {
  id: string;
  numero: string;
  fecha: string;
  motivo: string;
  total: number;
  reintegraStock: boolean;
  aplicadoCredito: number;
  reembolsado: number;
  metodoReembolso: MetodoPago | null;
  lineas: { lineaId: string; referencia: string; descripcion: string; cantidad: number; valor: number }[];
}

// ---------- Clientes y cartera ----------

export interface Cliente {
  id: string;
  tipoDocumento: string;
  numeroDocumento: string;
  nombre: string;
  telefono: string | null;
  whatsapp: string | null;
  email: string | null;
  direccion: string | null;
  ciudad: string | null;
  autorizaDatos: boolean;
  autorizaWhatsapp: boolean;
  fechaAutorizacion: string | null;
  creditoHabilitado: boolean;
  cupoCredito: number;
  notas: string | null;
  creadoEn: string;
}

export type EstadoCredito = 'al_dia' | 'vencido' | 'pagado' | 'anulado' | 'incobrable';

export interface CreditoResumen {
  id: string;
  ventaId: string;
  ventaNumero: string;
  clienteId: string;
  clienteNombre: string;
  clienteDocumento: string;
  responsableNombre: string;
  valorTotal: number;
  saldo: number;
  proximaCuotaFecha: string | null;
  proximaCuotaValor: number | null;
  diasMora: number;
  estado: EstadoCredito;
  creadoEn: string;
}

export interface Cuota {
  numero: number;
  fechaVencimiento: string;
  capital: number;
  interes: number;
  recargos: number;
  valor: number;
  pagado: number;
  pendiente: number;
  estado: 'pendiente' | 'parcial' | 'pagada' | 'vencida';
}

export interface Abono {
  id: string;
  numero: string;
  fecha: string;
  valor: number;
  metodoPago: MetodoPago;
  referencia: string | null;
  registradoPorNombre: string;
  estado: 'registrado' | 'anulado';
  notas: string | null;
}

export type CanalGestion = 'llamada' | 'whatsapp' | 'presencial_tienda' | 'email' | 'otro';
export type ResultadoGestion = 'contactado' | 'no_contesta' | 'promesa_pago' | 'pago_realizado' | 'rechaza' | 'numero_errado';

export interface Gestion {
  id: string;
  fecha: string;
  canal: CanalGestion;
  resultado: ResultadoGestion;
  fechaPromesaPago: string | null;
  valorPromesa: number | null;
  nota: string | null;
  automatica: boolean;
  usuarioNombre: string | null;
  advertencias?: string[] | null;
}

export interface ClienteCartera {
  id: string;
  tipoDocumento: string;
  numeroDocumento: string;
  nombre: string;
  telefono: string | null;
  whatsapp: string | null;
  autorizaWhatsapp: boolean;
  creditoHabilitado: boolean;
  cupoCredito: number;
}

export interface Credito {
  id: string;
  ventaId: string;
  ventaNumero: string;
  cliente: ClienteCartera;
  responsableNombre: string;
  valorTotal: number;
  cuotaInicial: number;
  capitalFinanciado: number;
  interesTotal: number;
  recargosTotal: number;
  saldo: number;
  tasaInteresMensualPct: number;
  tasaEfectivaAnualPct: number;
  numeroCuotas: number;
  frecuencia: string;
  fechaInicio: string;
  fechaVencimientoFinal: string;
  estado: EstadoCredito;
  diasMora: number;
  creadoEn: string;
  cuotas: Cuota[];
  abonos: Abono[];
  gestiones: Gestion[];
}

export interface Cargo {
  id: string;
  cuotaNumero: number | null;
  tipo: 'recargo_mora' | 'interes_mora' | 'otro';
  valor: number;
  fecha: string;
  automatico: boolean;
  estado: 'aplicado' | 'condonado';
  motivo: string | null;
  condonadoPorNombre: string | null;
  condonadoEn: string | null;
}

export interface FichaCliente {
  cliente: ClienteCartera;
  saldoTotal: number;
  creditosActivos: number;
  cupoDisponible: number | null;
  creditos: Credito[];
}

export interface AgendaCobro {
  creditoId: string;
  ventaNumero: string;
  clienteId: string;
  clienteNombre: string;
  telefono: string | null;
  whatsapp: string | null;
  autorizaWhatsapp: boolean;
  responsableNombre: string;
  motivo: 'promesa_hoy' | 'cuota_vencida';
  diasMora: number;
  valorVencido: number;
  valorPromesa: number | null;
  saldo: number;
  ultimaGestionFecha: string | null;
  ultimaGestionCanal: CanalGestion | null;
  ultimaGestionResultado: ResultadoGestion | null;
}

export interface ComprobanteAbono {
  abonoId: string;
  numero: string;
  fecha: string;
  valor: number;
  saldoDespues: number | null;
  texto: string;
  enlaceWhatsapp: string | null;
}

export interface SolicitudCreditoDetalle {
  id: string;
  cliente: ClienteResumen;
  solicitadoPor: string;
  solicitadoPorNombre: string;
  total: number;
  cuotaInicial: number;
  numeroCuotas: number;
  frecuencia: string;
  fechaPrimerVencimiento: string;
  estado: 'pendiente' | 'aprobada' | 'rechazada' | 'vencida' | 'cancelada';
  creadoEn: string;
  expiraEn: string;
  resueltoEn: string | null;
  motivoRechazo: string | null;
  ventaId: string | null;
  lineas: { productoId: string; referencia: string; descripcion: string; cantidad: number; precioUnitario: number; descuento: number }[];
  notas: string | null;
}
