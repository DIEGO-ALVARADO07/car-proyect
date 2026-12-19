/** Opciones del menú lateral. Cada una aparece solo si el usuario tiene su permiso. */
export interface OpcionMenu {
  ruta: string;
  texto: string;
  icono: string;
  /** null = todos los usuarios con sesión. */
  permiso: string | null;
  /** Marcar activa solo en la ruta exacta (por ejemplo, /ventas y no /ventas/nueva). */
  exacto?: boolean;
}

export const MENU: OpcionMenu[] = [
  { ruta: '/inicio', texto: 'Inicio', icono: 'home', permiso: null },
  { ruta: '/ventas/nueva', texto: 'Nueva venta', icono: 'point_of_sale', permiso: 'ventas.registrar' },
  { ruta: '/ventas', texto: 'Ventas', icono: 'receipt_long', permiso: 'ventas.registrar', exacto: true },
  { ruta: '/caja', texto: 'Mi caja', icono: 'payments', permiso: 'caja.operar' },
  { ruta: '/clientes', texto: 'Clientes', icono: 'group', permiso: 'ventas.registrar' },
  { ruta: '/cartera', texto: 'Cartera', icono: 'account_balance_wallet', permiso: 'cartera.ver' },
  { ruta: '/solicitudes-credito', texto: 'Solicitudes de crédito', icono: 'approval', permiso: 'ventas.registrar' },
  { ruta: '/productos', texto: 'Productos', icono: 'inventory_2', permiso: 'productos.ver' },
  { ruta: '/inventario/conteos', texto: 'Conteos físicos', icono: 'fact_check', permiso: 'inventario.contar' },
  { ruta: '/inventario/sin-movimiento', texto: 'Inventario quieto', icono: 'hourglass_bottom', permiso: 'reportes.ver' },
  { ruta: '/compras', texto: 'Compras', icono: 'shopping_cart', permiso: 'compras.gestionar' },
  { ruta: '/proveedores', texto: 'Proveedores', icono: 'local_shipping', permiso: 'proveedores.gestionar' },
  { ruta: '/usuarios', texto: 'Usuarios', icono: 'manage_accounts', permiso: 'usuarios.gestionar' },
];
