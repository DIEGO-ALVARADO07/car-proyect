/** Opciones del menú lateral. Cada una aparece solo si el usuario tiene su permiso. */
export interface OpcionMenu {
  ruta: string;
  texto: string;
  icono: string;
  /** null = todos los usuarios con sesión. */
  permiso: string | null;
  /** Marcar activa solo en la ruta exacta (por ejemplo, /ventas y no /ventas/nueva). */
  exacto?: boolean;
  /** Sección del menú; sin grupo va arriba. */
  grupo?: string;
  /** Solo para el Super Admin (la plataforma), sin importar los permisos de empresa. */
  superAdmin?: boolean;
}

export const MENU: OpcionMenu[] = [
  { ruta: '/inicio', texto: 'Inicio', icono: 'home', permiso: null },
  { ruta: '/ventas/nueva', texto: 'Nueva venta', icono: 'point_of_sale', permiso: 'ventas.registrar', grupo: 'Ventas' },
  { ruta: '/ventas', texto: 'Ventas', icono: 'receipt_long', permiso: 'ventas.registrar', exacto: true, grupo: 'Ventas' },
  { ruta: '/caja', texto: 'Mi caja', icono: 'payments', permiso: 'caja.operar', grupo: 'Ventas' },
  { ruta: '/clientes', texto: 'Clientes', icono: 'group', permiso: 'ventas.registrar', grupo: 'Ventas' },
  { ruta: '/cartera', texto: 'Cartera', icono: 'account_balance_wallet', permiso: 'cartera.ver', grupo: 'Crédito' },
  { ruta: '/solicitudes-credito', texto: 'Solicitudes', icono: 'approval', permiso: 'ventas.registrar', grupo: 'Crédito' },
  { ruta: '/productos', texto: 'Productos', icono: 'inventory_2', permiso: 'productos.ver', grupo: 'Inventario' },
  { ruta: '/importaciones', texto: 'Importar Excel', icono: 'upload_file', permiso: 'inventario.importar', grupo: 'Inventario' },
  { ruta: '/inventario/conteos', texto: 'Conteos físicos', icono: 'fact_check', permiso: 'inventario.contar', grupo: 'Inventario' },
  { ruta: '/inventario/sin-movimiento', texto: 'Inventario quieto', icono: 'hourglass_bottom', permiso: 'reportes.ver', grupo: 'Inventario' },
  { ruta: '/compras', texto: 'Compras', icono: 'shopping_cart', permiso: 'compras.gestionar', grupo: 'Compras' },
  { ruta: '/proveedores', texto: 'Proveedores', icono: 'local_shipping', permiso: 'proveedores.gestionar', grupo: 'Compras' },
  { ruta: '/gastos', texto: 'Gastos', icono: 'receipt', permiso: 'gastos.registrar', grupo: 'Dinero' },
  { ruta: '/calendario', texto: 'Calendario', icono: 'calendar_month', permiso: 'calendario.ver', grupo: 'Dinero' },
  { ruta: '/usuarios', texto: 'Usuarios', icono: 'manage_accounts', permiso: 'usuarios.gestionar', grupo: 'Administración' },
  { ruta: '/auditoria', texto: 'Auditoría', icono: 'history', permiso: 'auditoria.ver', grupo: 'Administración' },
  { ruta: '/admin/empresas', texto: 'Empresas', icono: 'domain', permiso: null, grupo: 'Plataforma', superAdmin: true },
  { ruta: '/admin/excel-eliminados', texto: 'Excel eliminados', icono: 'restore_from_trash', permiso: null, grupo: 'Plataforma', superAdmin: true },
  { ruta: '/admin/datos-legales', texto: 'Datos legales', icono: 'gavel', permiso: null, grupo: 'Plataforma', superAdmin: true },
  { ruta: '/admin/auditoria', texto: 'Auditoría global', icono: 'manage_search', permiso: null, grupo: 'Plataforma', superAdmin: true },
];
