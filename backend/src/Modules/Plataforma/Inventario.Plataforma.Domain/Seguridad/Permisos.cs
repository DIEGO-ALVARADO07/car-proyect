namespace Inventario.Plataforma.Domain.Seguridad;

/// <summary>
/// Códigos de permiso que usa el código para autorizar (los mismos de
/// docs/database/03_datos_iniciales.sql). Se guardan en la tabla permisos con Id fijo.
/// </summary>
public static class Permisos
{
    public const string UsuariosGestionar = "usuarios.gestionar";
    public const string SucursalesGestionar = "sucursales.gestionar";
    public const string ProductosVer = "productos.ver";
    public const string ProductosGestionar = "productos.gestionar";
    public const string ProductosVerCostos = "productos.ver_costos";
    public const string InventarioImportar = "inventario.importar";
    public const string ProveedoresGestionar = "proveedores.gestionar";
    public const string InventarioContar = "inventario.contar";
    public const string InventarioAjustar = "inventario.ajustar";
    public const string VentasRegistrar = "ventas.registrar";
    public const string VentasAnular = "ventas.anular";
    public const string VentasFacturacion = "ventas.facturacion";
    public const string CarteraVer = "cartera.ver";
    public const string CarteraAbonar = "cartera.abonar";
    public const string CarteraGestionar = "cartera.gestionar";
    public const string CajaOperar = "caja.operar";
    public const string CajaSupervisar = "caja.supervisar";
    public const string GastosRegistrar = "gastos.registrar";
    public const string FinanzasVer = "finanzas.ver";
    public const string ComprasGestionar = "compras.gestionar";
    public const string CalendarioGestionar = "calendario.gestionar";
    public const string CalendarioVer = "calendario.ver";
    public const string ReportesVer = "reportes.ver";
    public const string NotificacionesConfigurar = "notificaciones.configurar";
    public const string AuditoriaVer = "auditoria.ver";
    public const string CarteraAprobar = "cartera.aprobar";
    public const string CarteraPoliticas = "cartera.politicas";
    public const string CarteraCondonar = "cartera.condonar";
    public const string EmpresaConfigurar = "empresa.configurar";
    public const string VentasDescuentoLibre = "ventas.descuento_libre";

    /// <summary>Catálogo: (número fijo para el Id, código, módulo, descripción).</summary>
    public static readonly IReadOnlyList<(int Numero, string Codigo, string Modulo, string Descripcion)> Catalogo =
    [
        (1, UsuariosGestionar, "Plataforma", "Crear, editar y bloquear usuarios del negocio"),
        (2, SucursalesGestionar, "Plataforma", "Crear y editar sucursales"),
        (3, ProductosVer, "Catalogo", "Consultar productos, precio y stock"),
        (4, ProductosGestionar, "Catalogo", "Crear y editar productos y precios"),
        (5, ProductosVerCostos, "Catalogo", "Ver costos y márgenes"),
        (6, InventarioImportar, "Importacion", "Importar Excel y completar pendientes"),
        (7, ProveedoresGestionar, "Proveedores", "Crear y editar proveedores"),
        (8, InventarioContar, "Inventario", "Registrar cantidades en conteos asignados"),
        (9, InventarioAjustar, "Inventario", "Aprobar conteos y hacer ajustes"),
        (10, VentasRegistrar, "Ventas", "Registrar ventas de contado y crédito"),
        (11, VentasAnular, "Ventas", "Anular ventas y registrar devoluciones"),
        (12, VentasFacturacion, "Ventas", "Marcar ventas como facturadas"),
        (13, CarteraVer, "Cartera", "Consultar créditos y saldos"),
        (14, CarteraAbonar, "Cartera", "Registrar abonos y gestiones de cobro"),
        (15, CarteraGestionar, "Cartera", "Cupos, anulación y castigo de créditos"),
        (16, CajaOperar, "Caja", "Abrir y cerrar su propia caja"),
        (17, CajaSupervisar, "Caja", "Ver todas las cajas y aprobar diferencias"),
        (18, GastosRegistrar, "Finanzas", "Registrar gastos"),
        (19, FinanzasVer, "Finanzas", "Ver flujo de caja, márgenes y utilidad"),
        (20, ComprasGestionar, "Compras", "Faltantes, órdenes de compra, recepción y export"),
        (21, CalendarioGestionar, "Calendario", "Crear y ajustar obligaciones de pago"),
        (22, CalendarioVer, "Calendario", "Ver el calendario de pagos"),
        (23, ReportesVer, "Reportes", "Dashboards y exportaciones"),
        (24, NotificacionesConfigurar, "Notificaciones", "Reglas de notificación del negocio"),
        (25, AuditoriaVer, "Auditoria", "Consultar la bitácora de auditoría"),
        (26, CarteraAprobar, "Cartera", "Aprobar o rechazar el primer crédito de un cliente y habilitarlo"),
        (27, CarteraPoliticas, "Cartera", "Configurar intereses, recargos, aprobación y recordatorios de crédito"),
        (28, CarteraCondonar, "Cartera", "Condonar recargos por mora"),
        (29, EmpresaConfigurar, "Plataforma", "Configurar las reglas del negocio (stock negativo, ventas)"),
        (30, VentasDescuentoLibre, "Ventas", "Dar descuentos sin el tope de porcentaje del vendedor"),
    ];

    /// <summary>Permisos del rol base VENDEDOR. El DUEÑO tiene todos.</summary>
    public static readonly IReadOnlyList<string> DeVendedor =
    [
        ProductosVer, InventarioContar, VentasRegistrar, CarteraVer,
        CarteraAbonar, CajaOperar, GastosRegistrar, CalendarioVer,
    ];

    public static Guid IdDe(int numero) => new($"00000000-0000-7000-8002-{numero:D12}");
}
