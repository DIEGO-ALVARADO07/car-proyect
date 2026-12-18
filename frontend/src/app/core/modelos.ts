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
