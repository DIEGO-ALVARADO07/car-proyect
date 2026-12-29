/** Tipos de las respuestas de la API (solo lo que usa la web). Los enums llegan en snake_case. */

export interface Tokens {
  accessToken: string;
  accessTokenExpiraEn: string;
  refreshToken: string;
  refreshTokenExpiraEn: string;
  usuario: UsuarioActual;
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
  devoluciones: Devolucion[];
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
  autorizaLlamada: boolean;
  autorizaEmail: boolean;
  fechaAutorizacion: string | null;
  creditoHabilitado: boolean;
  cupoCredito: number;
  notas: string | null;
  creadoEn: string;
}

/** RNF-LEG-01: una autorización, un cambio de canales o un retiro. Un canal en `null` no está autorizado. */
export interface AutorizacionCliente {
  id: string;
  fecha: string;
  origen: 'ficha' | 'venta' | 'whatsapp' | 'anterior';
  usuarioNombre: string | null;
  datos: boolean;
  whatsapp: string | null;
  llamada: string | null;
  correo: string | null;
  texto: string;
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
  autorizaLlamada: boolean;
  autorizaEmail: boolean;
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
  /** Solo en el detalle del crédito. */
  cargos: Cargo[] | null;
  recordatorios: Recordatorio[] | null;
}

export interface Recordatorio {
  id: string;
  tipo: 'preventivo' | 'dia_vencimiento' | 'mora';
  fecha: string;
  destino: string | null;
  mensaje: string;
  estado: 'programado' | 'enviado' | 'entregado' | 'leido' | 'fallido' | 'omitido';
  motivoOmision: string | null;
  intentos: number;
  error: string | null;
  enviadoEn: string | null;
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

/** `cartera` es null sin permiso para ver la cartera. */
export interface FichaCliente {
  cliente: Cliente;
  cartera: CarteraCliente | null;
}

export interface CarteraCliente {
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
  autorizaLlamada: boolean;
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

// ---------- Catálogo e inventario ----------

export interface ProductoDetalle extends Producto {
  descripcion: string | null;
  categoriaId: string | null;
  marcaId: string | null;
  stockMaximo: number | null;
  atributos: Record<string, unknown>;
  proveedorPrincipalId: string | null;
  proveedorPrincipalNombre: string | null;
  creadoEn: string;
  actualizadoEn: string | null;
  /** Se devuelve al editar: así la API sabe si el producto cambió mientras tanto. */
  version: string;
}

export interface Categoria {
  id: string;
  nombre: string;
  categoriaPadreId: string | null;
  activa: boolean;
}

export interface Marca {
  id: string;
  nombre: string;
}

export interface DefinicionAtributo {
  clave: string;
  etiqueta: string;
  tipo: 'texto' | 'numero' | 'opcion' | 'lista' | 'si_no';
  opciones: string[] | null;
}

export interface PlantillaCatalogo {
  codigo: string;
  nombre: string;
  usaCompatibilidad: boolean;
  atributos: DefinicionAtributo[];
}

/** Listas de los formularios de productos. `proveedores` es null sin permiso para gestionarlos. */
export interface OpcionesCatalogo {
  categorias: Categoria[];
  marcas: Marca[];
  plantilla: PlantillaCatalogo;
  proveedores: ProveedorOpcion[] | null;
}

/** Un proveedor activo en una lista desplegable. */
export interface ProveedorOpcion {
  id: string;
  nombre: string;
  codigo: string | null;
}

export interface ProveedorDelProducto {
  proveedorId: string;
  proveedorCodigo: string | null;
  proveedorNombre: string;
  proveedorActivo: boolean;
  referenciaProveedor: string | null;
  costo: number | null;
  esPrincipal: boolean;
  tiempoEntregaDias: number | null;
}

export interface Compatibilidad {
  id: string;
  marcaVehiculo: string;
  lineaModelo: string | null;
  anioDesde: number | null;
  anioHasta: number | null;
  motor: string | null;
  nota: string | null;
}

export interface CambioPrecio {
  id: string;
  precioAnterior: number | null;
  precioNuevo: number | null;
  costoAnterior: number | null;
  costoNuevo: number | null;
  origen: 'manual' | 'importacion' | 'recepcion';
  fecha: string;
}

/** Todo lo que muestra la pantalla del producto. `historialPrecios` es null sin permiso para ver costos. */
export interface FichaProducto {
  producto: ProductoDetalle;
  existencias: Existencias;
  proveedores: ProveedorDelProducto[];
  compatibilidades: Compatibilidad[];
  plantilla: PlantillaCatalogo;
  historialPrecios: CambioPrecio[] | null;
}

export interface Existencias {
  productoId: string;
  referencia: string;
  nombre: string | null;
  unidadMedida: string;
  total: number;
  sucursales: { sucursalId: string; sucursalNombre: string; esPrincipal: boolean; cantidad: number }[];
}

export type TipoMovimientoInventario =
  | 'carga_inicial' | 'venta' | 'anulacion_venta' | 'devolucion' | 'compra' | 'ajuste_conteo' | 'ajuste_manual';

export interface MovimientoInventario {
  id: string;
  sucursalNombre: string;
  tipo: TipoMovimientoInventario;
  cantidad: number;
  costoUnitario: number | null;
  saldoResultante: number;
  documentoTipo: string | null;
  documentoId: string | null;
  motivo: string | null;
  fecha: string;
}

export type EstadoConteo = 'abierto' | 'en_revision' | 'aprobado' | 'cancelado';

export interface ConteoLinea {
  productoId: string;
  referencia: string;
  nombre: string | null;
  unidadMedida: string;
  ubicacion: string | null;
  cantidadSistema: number | null;
  cantidadContada: number | null;
  diferencia: number | null;
  contadoEn: string | null;
}

export interface Conteo {
  id: string;
  numero: string;
  nombre: string;
  sucursalNombre: string;
  alcance: 'total' | 'categoria' | 'ubicacion' | 'seleccion';
  estado: EstadoConteo;
  asignadoNombre: string | null;
  productos: number;
  contados: number;
  conDiferencia: number;
  creadoEn: string;
  aprobadoEn: string | null;
  lineas: ConteoLinea[];
}

/** Los totales son de todos los productos quietos; `items` trae solo la página pedida. */
export interface InventarioQuieto {
  dias: number;
  productos: number;
  unidades: number;
  valorInmovilizado: number | null;
  items: {
    productoId: string;
    referencia: string;
    nombre: string | null;
    ubicacion: string | null;
    stock: number;
    costoPromedio: number | null;
    valorInmovilizado: number | null;
    ultimaVenta: string | null;
    diasSinVender: number | null;
  }[];
}

// ---------- Proveedores y compras ----------

export interface Proveedor {
  id: string;
  codigo: string | null;
  nombre: string;
  nit: string | null;
  contactoNombre: string | null;
  telefono: string | null;
  whatsapp: string | null;
  email: string | null;
  direccion: string | null;
  ciudad: string | null;
  diasCredito: number;
  notas: string | null;
  activo: boolean;
}

export interface FichaProveedor {
  proveedor: Proveedor;
  marcas: Marca[];
  marcasDisponibles: Marca[];
  productos: GrupoMarca[];
}

export interface GrupoMarca {
  marcaId: string | null;
  marcaNombre: string | null;
  productos: { id: string; referencia: string; nombre: string | null; estado: string; precioVenta: number | null; referenciaProveedor: string | null; costo: number | null; esPrincipal: boolean }[];
}

export interface Faltante {
  productoId: string;
  referencia: string;
  nombre: string | null;
  categoria: string | null;
  marca: string | null;
  unidadMedida: string;
  stockActual: number;
  stockMinimo: number;
  stockMaximo: number | null;
  cantidadSugerida: number;
  proveedorId: string | null;
  proveedorNombre: string | null;
  referenciaProveedor: string | null;
  costoProveedor: number | null;
  otrosProveedores: number;
}

export interface GrupoFaltantes {
  proveedorId: string | null;
  proveedorNombre: string;
  proveedorCodigo: string | null;
  costoEstimado: number;
  productos: Faltante[];
}

export type EstadoOrden = 'borrador' | 'enviada' | 'parcial' | 'recibida' | 'cancelada';

export interface OrdenCompra {
  id: string;
  numero: string;
  fecha: string;
  fechaEsperada: string | null;
  estado: EstadoOrden;
  proveedorId: string;
  proveedorNombre: string;
  proveedorCodigo: string | null;
  totalEstimado: number;
  notas: string | null;
  creadoEn: string;
  enviadaEn: string | null;
  lineas: {
    id: string;
    productoId: string;
    referencia: string;
    nombre: string | null;
    referenciaProveedor: string | null;
    cantidadPedida: number;
    cantidadRecibida: number;
    pendiente: number;
    costoUnitario: number | null;
  }[];
}

export interface OrdenResumen {
  id: string;
  numero: string;
  fecha: string;
  estado: EstadoOrden;
  proveedorId: string;
  proveedorNombre: string;
  totalEstimado: number;
  productos: number;
}

export interface RecepcionLinea {
  id: string;
  linea: number;
  productoId: string | null;
  referencia: string | null;
  nombre: string | null;
  referenciaProveedor: string | null;
  descripcionFactura: string | null;
  incluida: boolean;
  cantidad: number;
  costoUnitario: number;
  subtotal: number;
  costoPromedioActual: number | null;
  precioVentaAnterior: number | null;
  precioVentaNuevo: number | null;
}

export type EstadoRecepcion = 'en_revision' | 'confirmada' | 'descartada';

export interface Recepcion {
  id: string;
  estado: EstadoRecepcion;
  origen: 'manual' | 'factura_pdf';
  fecha: string;
  proveedorId: string;
  proveedorNombre: string;
  ordenCompraId: string | null;
  ordenNumero: string | null;
  numeroFacturaProveedor: string | null;
  fechaFactura: string | null;
  total: number;
  totalFactura: number | null;
  diasCredito: number | null;
  fechaVencimientoPago: string | null;
  recibidoPorNombre: string;
  confirmadoEn: string | null;
  notas: string | null;
  archivoNombre: string | null;
  advertenciasLectura: string[];
  lineas: RecepcionLinea[];
}

export interface RecepcionResumen {
  id: string;
  estado: EstadoRecepcion;
  fecha: string;
  proveedorId: string;
  proveedorNombre: string;
  numeroFacturaProveedor: string | null;
  total: number;
  fechaVencimientoPago: string | null;
  ordenNumero: string | null;
  origen: 'manual' | 'factura_pdf';
}

// ---------- Usuarios y ajustes ----------

export interface Usuario {
  id: string;
  nombre: string;
  email: string;
  telefono: string | null;
  estado: 'invitado' | 'activo' | 'bloqueado';
  rol: string;
  rolNombre: string;
  sucursales: string[];
  descuentoMaximoPct: number;
  ultimoAcceso: string | null;
  creadoEn: string;
}

export interface Invitacion {
  usuario: Usuario;
  correoEnviado: boolean;
  enlaceInvitacion: string | null;
}

export interface Rol {
  id: string;
  codigo: string;
  nombre: string;
  descripcion: string | null;
  permisos: string[];
}

export interface Sucursal {
  id: string;
  nombre: string;
  ciudad: string | null;
  esPrincipal: boolean;
  activa: boolean;
  direccion: string | null;
  telefono: string | null;
}

export interface GestionUsuarios {
  usuarios: Usuario[];
  roles: Rol[];
  sucursales: Sucursal[];
}

/** Cada sección es null si el usuario no la puede cambiar. */
export interface AjustesEmpresa {
  configuracion: { permitirStockNegativo: boolean } | null;
  sucursales: Sucursal[] | null;
  politica: PoliticaCredito | null;
}

export interface PoliticaCredito {
  requiereAprobacionPrimerCredito: boolean;
  bloquearSiMora: boolean;
  horasValidezSolicitud: number;
  tipoInteres: 'ninguno' | 'simple_sobre_saldo' | 'fijo_sobre_total';
  tasaInteresMensualPct: number;
  tasaEfectivaAnualPct: number;
  tasaUsuraVigentePct: number | null;
  recargoMoraTipo: 'ninguno' | 'valor_fijo' | 'porcentaje_cuota';
  recargoMoraValor: number;
  recargoMoraPeriodicidad: 'unico' | 'mensual';
  diasGracia: number;
  recordatorioWhatsappActivo: boolean;
  diasRecordatorioPrevio: number;
  recordarDiaVencimiento: boolean;
  recordarMoraCadaDias: number;
  advertencia: string | null;
  actualizadoEn: string | null;
}

export interface Notificacion {
  id: string;
  evento: string;
  titulo: string;
  mensaje: string;
  entidadTipo: string | null;
  entidadId: string | null;
  leida: boolean;
  creadoEn: string;
}

export interface PreferenciasNotificacion {
  eventos: { evento: string; nombre: string; recibirPush: boolean; recibirWhatsapp: boolean; admiteWhatsapp: boolean }[];
  silencio: { desde: string; hasta: string } | null;
}

// ---------- Gastos y calendario ----------

export interface CategoriaGasto {
  id: string;
  nombre: string;
  activa: boolean;
}

export interface Gasto {
  id: string;
  categoriaGastoId: string;
  categoriaNombre: string;
  sesionCajaId: string | null;
  descripcion: string;
  valor: number;
  metodoPago: MetodoPago;
  fecha: string;
  registradoPorNombre: string;
  estado: 'registrado' | 'anulado';
  creadoEn: string;
}

export interface GastosPagina {
  items: Gasto[];
  numero: number;
  tamano: number;
  totalItems: number;
  total: number;
}

export type FrecuenciaObligacion = 'semanal' | 'quincenal' | 'mensual' | 'bimestral' | 'trimestral' | 'anual';

export interface Obligacion {
  id: string;
  nombre: string;
  descripcion: string | null;
  categoriaGastoId: string;
  categoriaNombre: string;
  proveedorId: string | null;
  proveedorNombre: string | null;
  recepcionId: string | null;
  montoEstimado: number;
  tipo: 'unica' | 'recurrente';
  frecuencia: FrecuenciaObligacion | null;
  fechaInicio: string;
  fechaFin: string | null;
  diasAviso: number;
  notificarWhatsapp: boolean;
  activa: boolean;
  proximoVencimiento: string | null;
}

export interface Ocurrencia {
  obligacionId: string;
  nombre: string;
  categoriaNombre: string;
  proveedorNombre: string | null;
  fechaOriginal: string;
  fechaVencimiento: string;
  monto: number;
  estado: 'pendiente' | 'pagado' | 'vencido' | 'omitido';
  ajustada: boolean;
  pagadoEn: string | null;
  montoPagado: number | null;
  gastoId: string | null;
  diasParaVencer: number;
}

export interface Calendario {
  desde: string;
  hasta: string;
  totalPendiente: number;
  totalVencido: number;
  totalPagado: number;
  ocurrencias: Ocurrencia[];
}

// ---------- Importación desde Excel ----------

export interface Importacion {
  id: string;
  nombreArchivo: string;
  estado: 'vista_previa' | 'procesando' | 'procesada' | 'cancelada';
  totalFilas: number;
  filasOk: number;
  filasPendientes: number;
  filasDuplicadas: number;
  filasError: number;
  productosCreados: number;
  productosActualizados: number;
  filasOmitidas: number;
  filasFallidas: number;
  /** Avance mientras se guarda: filas ya resueltas de `totalFilas`. */
  filasProcesadas: number;
  columnasReconocidas: string[];
  proveedoresNoEncontrados: string[];
  creadoEn: string;
  procesadaEn: string | null;
}

/** Lo que pasaría al deshacer una importación, para mostrarlo antes de confirmar. */
export interface PlanDeshacer {
  retirar: number;
  /** De los que se retiran, los que alguien cambió a mano. */
  editados: number;
  conservar: number;
  /** Ya existían y la importación los actualizó: conservan los datos del archivo. */
  actualizados: number;
  /** Los primeros 50 que se conservan. */
  conservados: { id: string; referencia: string; nombre: string | null; motivo: string }[];
}

export interface ImportacionDeshecha {
  importacion: Importacion;
  retirados: number;
  conservados: number;
}

/** Qué pasó con los productos al eliminar su importación. */
export interface ProductosEliminados {
  borrados: number;
  /** Ya estaban en uso: quedaron inactivos y sin stock. */
  inactivados: number;
  /** Ya estaban en uso y siguen en el inventario. */
  conservados: number;
}

export interface ProductosRestaurados {
  restaurados: number;
  /** La empresa ya tiene otro producto con esa referencia. */
  sinRestaurar: number;
}

/** Un Excel que eliminó una empresa y que el Super Admin todavía puede reactivar. */
export interface ImportacionEliminada {
  id: string;
  empresaId: string;
  empresa: string;
  nombreArchivo: string;
  estado: Importacion['estado'];
  totalFilas: number;
  productosCreados: number;
  creadoEn: string;
  eliminadaEn: string;
  eliminadaPor: string | null;
  seBorraEn: string;
}

export type AccionDuplicado = 'omitir' | 'actualizar' | 'crear_nuevo';

export interface FilaImportacion {
  id: string;
  numeroFila: number;
  resultado: 'ok' | 'pendiente' | 'duplicada' | 'error';
  accionDuplicado: AccionDuplicado | null;
  productoExistenteId: string | null;
  datos: {
    referencia: string | null;
    referenciaGenerada: boolean;
    nombre: string | null;
    categoria: string | null;
    marca: string | null;
    costo: number | null;
    precioVenta: number | null;
    cantidad: number | null;
    proveedor: string | null;
  };
  observaciones: string[];
  procesada: boolean;
  productoId: string | null;
  estadoProducto: string | null;
  errorProceso: string | null;
}

export interface ResumenPendientes {
  total: number;
  porCampo: Record<string, number>;
}

// ---------- Avisos de la empresa y auditoría ----------

export interface ReglaNotificacion {
  evento: string;
  nombre: string;
  descripcion: string | null;
  destinatario: 'dueno' | 'vendedores' | 'responsable' | 'solicitante' | 'cliente' | 'todos';
  activa: boolean;
  canalInapp: boolean;
  canalPush: boolean;
  canalWhatsapp: boolean;
  admiteWhatsapp: boolean;
  parametros: Record<string, string>;
}

export interface EnvioNotificacion {
  id: string;
  evento: string;
  titulo: string;
  usuarioNombre: string;
  canal: 'push' | 'whatsapp';
  estado: 'pendiente' | 'enviado' | 'entregado' | 'leido' | 'fallido' | 'omitido';
  intentos: number;
  error: string | null;
  costoUsd: number | null;
  creadoEn: string;
  enviadoEn: string | null;
}

export interface UsoWhatsapp {
  periodo: string;
  mensajesEnviados: number;
  tope: number | null;
  costoUsd: number;
}

export interface ConfiguracionAvisos {
  reglas: ReglaNotificacion[];
  whatsapp: UsoWhatsapp;
}

export interface RegistroAuditoria {
  id: string;
  fecha: string;
  tenantId: string | null;
  usuarioId: string | null;
  usuarioNombre: string | null;
  impersonadoPor: string | null;
  accion: string;
  entidad: string;
  entidadId: string | null;
  valoresAnteriores: Record<string, unknown> | null;
  valoresNuevos: Record<string, unknown> | null;
  ip: string | null;
}

// ---------- Super Admin ----------

export interface EmpresaAdmin {
  id: string;
  nombreComercial: string;
  nit: string | null;
  plan: string;
  estado: 'activo' | 'suspendido' | 'cancelado';
  emailContacto: string | null;
  telefonoContacto: string | null;
  usuarios: number;
  maxUsuarios: number | null;
  sucursalesActivas: number;
  maxSucursales: number | null;
  creadoEn: string;
}

export interface ValorUvt {
  anio: number;
  valor: number;
  topeFacturaElectronica: number;
}

export interface TasaUsura {
  vigenciaDesde: string;
  vigenciaHasta: string;
  tasaEfectivaAnualPct: number;
  tasaMensualEquivalentePct: number;
  fuente: string | null;
  actualizadoEn: string;
}

export interface FestivosAnio {
  anio: number;
  cargados: boolean;
  festivos: { fecha: string; nombre: string }[];
}
