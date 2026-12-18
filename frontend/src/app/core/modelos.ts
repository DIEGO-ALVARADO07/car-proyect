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
