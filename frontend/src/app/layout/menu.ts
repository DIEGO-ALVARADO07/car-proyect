/** Opciones del menú lateral. Cada una aparece solo si el usuario tiene su permiso. */
export interface OpcionMenu {
  ruta: string;
  texto: string;
  icono: string;
  /** null = todos los usuarios con sesión. */
  permiso: string | null;
}

export const MENU: OpcionMenu[] = [
  { ruta: '/inicio', texto: 'Inicio', icono: 'home', permiso: null },
  { ruta: '/productos', texto: 'Productos', icono: 'inventory_2', permiso: 'productos.ver' },
];
