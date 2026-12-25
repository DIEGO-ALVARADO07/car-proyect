using System.Text.Json;
using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

public enum EstadoProducto
{
    /// <summary>Datos completos: se puede vender.</summary>
    Activo,
    /// <summary>Le faltan datos (ver <see cref="Producto.CamposFaltantes"/>); va a la bandeja de pendientes.</summary>
    Pendiente,
    /// <summary>Retirado del catálogo por el usuario; conserva su historia.</summary>
    Inactivo,
}

/// <summary>Datos descriptivos del producto (precio y costo se cambian aparte, con historial).</summary>
public sealed record DatosProducto(
    string Referencia,
    string? Nombre = null,
    string? Descripcion = null,
    Guid? CategoriaId = null,
    Guid? MarcaId = null,
    string? UnidadMedida = null,
    decimal StockMinimo = 0,
    decimal? StockMaximo = null,
    string? Ubicacion = null);

/// <summary>
/// RF-CAT-01: artículo que vende el negocio. La referencia es única por empresa (RN-02).
/// Cada producto es de una sola marca (RN-24): la misma pieza en otra marca es otro producto.
/// Un producto al que le faltan datos queda <see cref="EstadoProducto.Pendiente"/> con la lista
/// de campos faltantes, en vez de rechazarse: así ninguna fila del Excel se pierde (RF-IMP-04).
/// </summary>
public sealed class Producto : AggregateRoot, ITenantEntity, IAuditable
{
    public const int MaxReferencia = 60;
    public const int MaxNombre = 200;
    public const int MaxDescripcion = 4000;
    public const int MaxUnidad = 10;
    public const int MaxUbicacion = 60;
    public const string UnidadPorDefecto = "UND";
    public const int MaxCompatibilidades = 300;

    /// <summary>Nombres de los campos que pueden faltar (se guardan en campos_faltantes).</summary>
    public static class Campos
    {
        public const string Nombre = "nombre";
        public const string PrecioVenta = "precio_venta";
        public const string Costo = "costo";
        public const string Categoria = "categoria";
        public const string Proveedor = "proveedor";
    }

    private readonly List<ProductoProveedor> _proveedores = [];
    private readonly List<CompatibilidadVehicular> _compatibilidades = [];

    public Guid TenantId { get; private set; }
    public string Referencia { get; private set; } = null!;
    public string? Nombre { get; private set; }
    public string? Descripcion { get; private set; }
    public Guid? CategoriaId { get; private set; }
    public Guid? MarcaId { get; private set; }
    public string UnidadMedida { get; private set; } = UnidadPorDefecto;
    public decimal? CostoPromedio { get; private set; }
    public decimal? PrecioVenta { get; private set; }
    public decimal StockMinimo { get; private set; }
    public decimal? StockMaximo { get; private set; }
    public string? Ubicacion { get; private set; }
    public EstadoProducto Estado { get; private set; }
    public string[] CamposFaltantes { get; private set; } = [];

    /// <summary>RF-CAT-02: atributos extra según la plantilla de industria (ej. referencia OEM, lado).</summary>
    public IReadOnlyDictionary<string, JsonElement> Atributos { get; private set; } = new Dictionary<string, JsonElement>();
    public Guid? CreadoPor { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    /// <summary>
    /// Momento del último cambio. Quien edita devuelve la que leyó: si ya no es la misma, otra persona
    /// o una recepción cambió el producto mientras tanto.
    /// </summary>
    public DateTimeOffset Version => ActualizadoEn ?? CreadoEn;

    /// <summary>Proveedor principal y alternos (RF-PRV-03). Hay que cargarlos para modificar el producto.</summary>
    public IReadOnlyCollection<ProductoProveedor> Proveedores => _proveedores.AsReadOnly();

    /// <summary>Vehículos compatibles (RF-CAT-03). Hay que cargarlos para modificarlos.</summary>
    public IReadOnlyCollection<CompatibilidadVehicular> Compatibilidades => _compatibilidades.AsReadOnly();

    private Producto() { }

    /// <summary>Crea el producto sin precio ni costo; se asignan con <see cref="CambiarPrecios"/>.</summary>
    public static Producto Crear(Guid tenantId, DatosProducto datos, Guid? creadoPor, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty) throw new DomainException("El producto debe pertenecer a una empresa.");

        var producto = new Producto { TenantId = tenantId, CreadoPor = creadoPor, CreadoEn = ahora };
        producto.AplicarDatos(datos);
        producto.RecalcularEstado();
        return producto;
    }

    public void Actualizar(DatosProducto datos, DateTimeOffset ahora)
    {
        AplicarDatos(datos);
        ActualizadoEn = ahora;
        RecalcularEstado();
    }

    /// <summary>
    /// RF-CAT-07: cambia precio de venta y costo. Devuelve el registro de historial si alguno de
    /// los dos cambió (el que llama lo guarda), o null si quedaron iguales.
    /// </summary>
    public HistorialPrecio? CambiarPrecios(
        decimal? precioVenta, decimal? costo, OrigenPrecio origen, Guid? usuarioId, DateTimeOffset ahora)
    {
        if (precioVenta is <= 0) throw new DomainException("El precio de venta debe ser mayor que cero.");
        if (costo is < 0) throw new DomainException("El costo no puede ser negativo.");
        ValidarDecimales(precioVenta, 2, "El precio de venta");
        ValidarDecimales(costo, 2, "El costo");

        if (precioVenta == PrecioVenta && costo == CostoPromedio) return null;

        var precioAnterior = PrecioVenta;
        var costoAnterior = CostoPromedio;
        PrecioVenta = precioVenta;
        CostoPromedio = costo;
        ActualizadoEn = ahora;
        RecalcularEstado();

        return new HistorialPrecio(this, precioAnterior, costoAnterior, origen, usuarioId, ahora);
    }

    public void Inactivar(DateTimeOffset ahora)
    {
        Estado = EstadoProducto.Inactivo;
        ActualizadoEn = ahora;
    }

    /// <summary>Vuelve a activo, o a pendiente si todavía le faltan datos.</summary>
    public void Activar(DateTimeOffset ahora)
    {
        Estado = EstadoProducto.Activo;
        ActualizadoEn = ahora;
        RecalcularEstado();
    }

    /// <summary>
    /// RF-PRV-03: agrega o actualiza un proveedor del producto. El primero queda como principal;
    /// si se marca otro como principal, el anterior pasa a alterno (un solo principal).
    /// </summary>
    /// <param name="conservarCosto">true si el usuario no puede ver costos: no cambia el costo guardado.</param>
    /// <returns>true si el proveedor es nuevo para este producto.</returns>
    public bool AsignarProveedor(CondicionesProveedor condiciones, bool conservarCosto, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(condiciones);

        var existente = _proveedores.Find(p => p.ProveedorId == condiciones.ProveedorId);
        var nuevo = existente is null;
        var proveedor = existente ?? new ProductoProveedor(this, condiciones.ProveedorId);
        proveedor.Aplicar(condiciones, conservarCosto && !nuevo);
        if (nuevo) _proveedores.Add(proveedor);

        if (condiciones.EsPrincipal || !_proveedores.Exists(p => p.EsPrincipal))
        {
            foreach (var otro in _proveedores) otro.EsPrincipal = false;
            proveedor.EsPrincipal = true;
        }

        ActualizadoEn = ahora;
        RecalcularEstado();
        return nuevo;
    }

    /// <summary>Quita un proveedor. Si era el principal, el alterno más antiguo pasa a principal.</summary>
    public bool QuitarProveedor(Guid proveedorId, DateTimeOffset ahora)
    {
        var proveedor = _proveedores.Find(p => p.ProveedorId == proveedorId);
        if (proveedor is null) return false;

        _proveedores.Remove(proveedor);
        if (proveedor.EsPrincipal && _proveedores.Count > 0)
            _proveedores.OrderBy(p => p.Id).First().EsPrincipal = true;

        ActualizadoEn = ahora;
        RecalcularEstado();
        return true;
    }

    /// <summary>
    /// RF-CAT-02: reemplaza los atributos extra. Se validan contra el esquema de la plantilla de
    /// industria de la empresa (claves que no existen se rechazan; valores vacíos se quitan).
    /// </summary>
    public void DefinirAtributos(
        IReadOnlyList<DefinicionAtributo> esquema, IReadOnlyDictionary<string, JsonElement>? valores, DateTimeOffset ahora)
    {
        Atributos = AtributosProducto.Normalizar(esquema, valores);
        ActualizadoEn = ahora;
    }

    /// <summary>RF-CAT-03: agrega un vehículo compatible (no se permite repetir el mismo vehículo).</summary>
    public CompatibilidadVehicular AgregarCompatibilidad(DatosCompatibilidad datos, DateTimeOffset ahora)
    {
        if (_compatibilidades.Count >= MaxCompatibilidades)
            throw new DomainException($"Un producto admite máximo {MaxCompatibilidades} vehículos compatibles.");

        var compatibilidad = new CompatibilidadVehicular(this, datos, ahora);
        ValidarNoRepetida(compatibilidad);
        _compatibilidades.Add(compatibilidad);
        ActualizadoEn = ahora;
        return compatibilidad;
    }

    /// <returns>La compatibilidad modificada, o null si no es de este producto.</returns>
    public CompatibilidadVehicular? ActualizarCompatibilidad(Guid compatibilidadId, DatosCompatibilidad datos, DateTimeOffset ahora)
    {
        var compatibilidad = _compatibilidades.Find(c => c.Id == compatibilidadId);
        if (compatibilidad is null) return null;

        compatibilidad.Aplicar(datos, ahora);
        ValidarNoRepetida(compatibilidad);
        ActualizadoEn = ahora;
        return compatibilidad;
    }

    public bool QuitarCompatibilidad(Guid compatibilidadId, DateTimeOffset ahora)
    {
        var quitada = _compatibilidades.RemoveAll(c => c.Id == compatibilidadId) > 0;
        if (quitada) ActualizadoEn = ahora;
        return quitada;
    }

    private void ValidarNoRepetida(CompatibilidadVehicular compatibilidad)
    {
        if (_compatibilidades.Exists(c => c.Id != compatibilidad.Id && c.MismoVehiculo(compatibilidad)))
            throw new DomainException("Ese vehículo ya está en las compatibilidades del producto.");
    }

    /// <summary>RN-03: solo se vende un producto activo (con precio).</summary>
    public bool SePuedeVender => Estado == EstadoProducto.Activo && PrecioVenta is > 0;

    public static string NormalizarReferencia(string referencia) =>
        Texto.Codigo(referencia, MaxReferencia, "La referencia")
        ?? throw new DomainException("La referencia es obligatoria.");

    private void AplicarDatos(DatosProducto datos)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (datos.StockMinimo < 0) throw new DomainException("El stock mínimo no puede ser negativo.");
        if (datos.StockMaximo is { } maximo && maximo < datos.StockMinimo)
            throw new DomainException("El stock máximo no puede ser menor que el mínimo.");
        ValidarDecimales(datos.StockMinimo, 3, "El stock mínimo");
        ValidarDecimales(datos.StockMaximo, 3, "El stock máximo");

        Referencia = NormalizarReferencia(datos.Referencia);
        Nombre = Texto.Opcional(datos.Nombre, MaxNombre, "El nombre");
        Descripcion = Texto.Opcional(datos.Descripcion, MaxDescripcion, "La descripción");
        CategoriaId = datos.CategoriaId;
        MarcaId = datos.MarcaId;
        UnidadMedida = Texto.Codigo(datos.UnidadMedida, MaxUnidad, "La unidad de medida") ?? UnidadPorDefecto;
        StockMinimo = datos.StockMinimo;
        StockMaximo = datos.StockMaximo;
        Ubicacion = Texto.Opcional(datos.Ubicacion, MaxUbicacion, "La ubicación");
    }

    /// <summary>Calcula los campos faltantes y, salvo que esté inactivo, el estado activo/pendiente.</summary>
    private void RecalcularEstado()
    {
        var faltantes = new List<string>(5);
        if (Nombre is null) faltantes.Add(Campos.Nombre);
        if (PrecioVenta is null) faltantes.Add(Campos.PrecioVenta);
        if (CostoPromedio is null) faltantes.Add(Campos.Costo);
        if (CategoriaId is null) faltantes.Add(Campos.Categoria);
        if (_proveedores.Count == 0) faltantes.Add(Campos.Proveedor);
        CamposFaltantes = [.. faltantes];

        if (Estado != EstadoProducto.Inactivo)
            Estado = faltantes.Count == 0 ? EstadoProducto.Activo : EstadoProducto.Pendiente;
    }

    private static void ValidarDecimales(decimal? valor, int decimales, string campo)
    {
        if (valor is { } v && decimal.Round(v, decimales) != v)
            throw new DomainException($"{campo} admite máximo {decimales} decimales.");
    }
}
