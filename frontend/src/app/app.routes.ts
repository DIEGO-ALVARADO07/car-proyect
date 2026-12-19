import { Routes } from '@angular/router';
import { conAlgunPermiso, conPermiso, conSesion, sinSesion } from './core/guardas';

export const routes: Routes = [
  // Sin sesión: entrar y crear o recuperar la contraseña con el enlace del correo.
  { path: 'login', canActivate: [sinSesion], loadComponent: () => import('./paginas/cuenta/login').then(m => m.Login), title: 'Entrar' },
  {
    path: 'olvide-contrasena',
    canActivate: [sinSesion],
    loadComponent: () => import('./paginas/cuenta/olvide-contrasena').then(m => m.OlvideContrasena),
    title: 'Recuperar la contraseña',
  },
  {
    path: 'activar-cuenta',
    loadComponent: () => import('./paginas/cuenta/nueva-contrasena').then(m => m.NuevaContrasena),
    data: { invitacion: true },
    title: 'Crear la contraseña',
  },
  {
    path: 'restablecer-contrasena',
    loadComponent: () => import('./paginas/cuenta/nueva-contrasena').then(m => m.NuevaContrasena),
    data: { invitacion: false },
    title: 'Contraseña nueva',
  },

  // Con sesión: dentro del marco con el menú.
  {
    path: '',
    canActivate: [conSesion],
    loadComponent: () => import('./layout/estructura').then(m => m.Estructura),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'inicio' },
      { path: 'inicio', loadComponent: () => import('./paginas/inicio/inicio').then(m => m.Inicio), title: 'Inicio' },
      {
        path: 'productos',
        canActivate: [conPermiso('productos.ver')],
        loadComponent: () => import('./paginas/productos/productos').then(m => m.Productos),
        title: 'Productos',
      },
      {
        path: 'productos/nuevo',
        canActivate: [conPermiso('productos.gestionar')],
        loadComponent: () => import('./paginas/productos/formulario-producto').then(m => m.FormularioProducto),
        title: 'Producto nuevo',
      },
      {
        path: 'productos/:id',
        canActivate: [conPermiso('productos.ver')],
        loadComponent: () => import('./paginas/productos/detalle-producto').then(m => m.DetalleProducto),
        title: 'Producto',
      },
      {
        path: 'productos/:id/editar',
        canActivate: [conPermiso('productos.gestionar')],
        loadComponent: () => import('./paginas/productos/formulario-producto').then(m => m.FormularioProducto),
        title: 'Editar producto',
      },
      {
        path: 'inventario/conteos',
        canActivate: [conPermiso('inventario.contar')],
        loadComponent: () => import('./paginas/inventario/conteos').then(m => m.Conteos),
        title: 'Conteos físicos',
      },
      {
        path: 'inventario/conteos/:id',
        canActivate: [conPermiso('inventario.contar')],
        loadComponent: () => import('./paginas/inventario/detalle-conteo').then(m => m.DetalleConteo),
        title: 'Conteo',
      },
      {
        path: 'inventario/sin-movimiento',
        canActivate: [conPermiso('reportes.ver')],
        loadComponent: () => import('./paginas/inventario/inventario-quieto').then(m => m.InventarioQuieto),
        title: 'Inventario quieto',
      },
      {
        path: 'proveedores',
        canActivate: [conPermiso('proveedores.gestionar')],
        loadComponent: () => import('./paginas/proveedores/proveedores').then(m => m.Proveedores),
        title: 'Proveedores',
      },
      {
        path: 'gastos',
        canActivate: [conPermiso('gastos.registrar')],
        loadComponent: () => import('./paginas/gastos/gastos').then(m => m.Gastos),
        title: 'Gastos',
      },
      {
        path: 'calendario',
        canActivate: [conPermiso('calendario.ver')],
        loadComponent: () => import('./paginas/calendario/calendario').then(m => m.Calendario),
        title: 'Calendario de pagos',
      },
      {
        path: 'calendario/obligaciones',
        canActivate: [conPermiso('calendario.ver')],
        loadComponent: () => import('./paginas/calendario/obligaciones').then(m => m.Obligaciones),
        title: 'Pagos del negocio',
      },
      { path: 'mi-cuenta', loadComponent: () => import('./paginas/cuenta/mi-cuenta').then(m => m.MiCuenta), title: 'Mi cuenta' },
      {
        path: 'usuarios',
        canActivate: [conPermiso('usuarios.gestionar')],
        loadComponent: () => import('./paginas/usuarios/usuarios').then(m => m.Usuarios),
        title: 'Usuarios',
      },
      {
        path: 'ajustes',
        canActivate: [conAlgunPermiso('empresa.configurar', 'sucursales.gestionar', 'cartera.politicas')],
        loadComponent: () => import('./paginas/ajustes/ajustes').then(m => m.Ajustes),
        title: 'Ajustes del negocio',
      },
      { path: 'compras', pathMatch: 'full', redirectTo: 'compras/faltantes' },
      {
        path: 'compras/faltantes',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/faltantes').then(m => m.Faltantes),
        title: 'Faltantes',
      },
      {
        path: 'compras/ordenes',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/ordenes').then(m => m.Ordenes),
        title: 'Órdenes de compra',
      },
      {
        path: 'compras/ordenes/nueva',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/nueva-orden').then(m => m.NuevaOrden),
        title: 'Orden nueva',
      },
      {
        path: 'compras/ordenes/:id',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/detalle-orden').then(m => m.DetalleOrden),
        title: 'Orden de compra',
      },
      {
        path: 'compras/recepciones',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/recepciones').then(m => m.Recepciones),
        title: 'Recepciones',
      },
      {
        path: 'compras/recepciones/nueva',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/nueva-recepcion').then(m => m.NuevaRecepcion),
        title: 'Recepción sin orden',
      },
      {
        path: 'compras/recepciones/:id',
        canActivate: [conPermiso('compras.gestionar')],
        loadComponent: () => import('./paginas/compras/recepcion').then(m => m.RecepcionRevision),
        title: 'Recepción',
      },
      {
        path: 'caja',
        canActivate: [conPermiso('caja.operar')],
        loadComponent: () => import('./paginas/caja/caja').then(m => m.Caja),
        title: 'Mi caja',
      },
      {
        path: 'ventas',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/ventas/ventas').then(m => m.Ventas),
        title: 'Ventas',
      },
      {
        path: 'ventas/nueva',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/ventas/nueva-venta').then(m => m.NuevaVenta),
        title: 'Nueva venta',
      },
      {
        path: 'ventas/:id',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/ventas/detalle-venta').then(m => m.DetalleVenta),
        title: 'Venta',
      },
      {
        path: 'clientes',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/clientes/clientes').then(m => m.Clientes),
        title: 'Clientes',
      },
      {
        path: 'clientes/:id',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/clientes/detalle-cliente').then(m => m.DetalleCliente),
        title: 'Cliente',
      },
      {
        path: 'cartera',
        canActivate: [conPermiso('cartera.ver')],
        loadComponent: () => import('./paginas/cartera/cartera').then(m => m.Cartera),
        title: 'Cartera',
      },
      {
        path: 'cartera/agenda',
        canActivate: [conPermiso('cartera.ver')],
        loadComponent: () => import('./paginas/cartera/agenda').then(m => m.Agenda),
        title: 'Agenda de cobro',
      },
      {
        path: 'cartera/:id',
        canActivate: [conPermiso('cartera.ver')],
        loadComponent: () => import('./paginas/cartera/detalle-credito').then(m => m.DetalleCredito),
        title: 'Crédito',
      },
      {
        path: 'solicitudes-credito',
        canActivate: [conPermiso('ventas.registrar')],
        loadComponent: () => import('./paginas/cartera/solicitudes').then(m => m.Solicitudes),
        title: 'Solicitudes de crédito',
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
